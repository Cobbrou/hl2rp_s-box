#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Inventory;
using Nexus.Items;
using Nexus.Items.Behaviors;
using Nexus.Persistence;
using Nexus.Player;

namespace Nexus.Economy;

/// <summary>
/// Host-only service managing character token wallets, physical token withdrawal/deposit,
/// player-to-player transfers, audit logs (<c>money.*</c>) and abnormal hourly gain alerts
/// (docs/04-mecaniques.md §5.1, docs/08-administration.md §6).
/// </summary>
public sealed class WalletService
{
	const float HourSeconds = 3600f;
	const float AlertCooldownSeconds = 300f;

	readonly IPersistenceProvider persistence;
	readonly NexusLogger logger;
	readonly AccountService accounts;
	readonly CharacterService characters;
	readonly ItemRegistry items;
	readonly InventoryService inventory;
	readonly PawnService pawns;
	readonly Func<AccountSession, string, bool> hasPermission;
	readonly Action<Connection, string, Dictionary<string, string>?> notify;
	readonly Action<Connection, int> sendBalance;
	readonly Func<float> clock;

	readonly Dictionary<ulong, Queue<(float Time, int Amount)>> hourlyGains = new();
	readonly Dictionary<ulong, float> lastAlertAt = new();

	public EconomySettings Settings { get; }

	public WalletService(
		IPersistenceProvider persistence,
		NexusLogger logger,
		EconomySettings settings,
		AccountService accounts,
		CharacterService characters,
		ItemRegistry items,
		InventoryService inventory,
		PawnService pawns,
		Func<AccountSession, string, bool> hasPermission,
		Action<Connection, string, Dictionary<string, string>?> notify,
		Action<Connection, int> sendBalance,
		Func<float> clock )
	{
		this.persistence = persistence;
		this.logger = logger;
		Settings = settings;
		this.accounts = accounts;
		this.characters = characters;
		this.items = items;
		this.inventory = inventory;
		this.pawns = pawns;
		this.hasPermission = hasPermission;
		this.notify = notify;
		this.sendBalance = sendBalance;
		this.clock = clock;
	}

	public int GetBalance( CharacterRecord character ) => character.Wallet;

	public void AttachPlayer( Connection connection, CharacterRecord character )
	{
		if ( connection.IsActive )
			sendBalance( connection, character.Wallet );
	}

	public void DetachPlayer( Connection connection )
	{
		if ( connection.IsActive )
			sendBalance( connection, 0 );
	}

	public void RefreshPlayer( Connection connection )
	{
		var character = characters.GetActive( connection );
		if ( character is not null && connection.IsActive )
			sendBalance( connection, character.Wallet );
	}

	/// <summary>
	/// Credit <paramref name="amount"/> tokens to <paramref name="target"/>, persist, replicate and log.
	/// </summary>
	public WalletResult TryAdd(
		CharacterRecord target,
		int amount,
		string reason,
		LogActor? actor = null,
		string logType = "money.add",
		Dictionary<string, object?>? payload = null,
		bool trackGainAlert = true )
	{
		if ( amount <= 0 )
			return WalletResult.Fail( "err.economy.bad_amount", balance: target.Wallet );

		var next = (long)target.Wallet + amount;
		if ( next > int.MaxValue )
			return WalletResult.Fail( "err.economy.overflow", balance: target.Wallet );

		var before = target.Wallet;
		target.Wallet = (int)next;
		SaveAndReplicate( target );

		var data = BuildPayload( payload, amount, before, target.Wallet, reason );
		logger.Write( logType, $"{target.Name} +{amount} tokens ({reason}, balance {before} → {target.Wallet})",
			actor,
			target: CharacterActor( target ),
			payload: data );

		if ( trackGainAlert )
			RecordGainAndCheckAlert( target, amount );

		return WalletResult.Success( target.Wallet );
	}

	/// <summary>
	/// Deduct <paramref name="amount"/> tokens from <paramref name="target"/> if they can afford it.
	/// </summary>
	public WalletResult TrySpend(
		CharacterRecord target,
		int amount,
		string reason,
		LogActor? actor = null,
		string logType = "money.spend",
		Dictionary<string, object?>? payload = null )
	{
		if ( amount <= 0 )
			return WalletResult.Fail( "err.economy.bad_amount", balance: target.Wallet );

		if ( target.Wallet < amount )
		{
			return WalletResult.Fail( "err.economy.insufficient_funds", new Dictionary<string, string>
			{
				["Needed"] = amount.ToString(),
				["Balance"] = target.Wallet.ToString()
			}, target.Wallet );
		}

		var before = target.Wallet;
		target.Wallet -= amount;
		SaveAndReplicate( target );

		var data = BuildPayload( payload, -amount, before, target.Wallet, reason );
		logger.Write( logType, $"{target.Name} -{amount} tokens ({reason}, balance {before} → {target.Wallet})",
			actor,
			target: CharacterActor( target ),
			payload: data );

		return WalletResult.Success( target.Wallet );
	}

	/// <summary>
	/// Staff adjustment (<c>/givemoney</c>): positive or negative non-zero delta, clamped at 0.
	/// </summary>
	public WalletResult TryAdminAdjust( CharacterRecord target, int delta, LogActor actor )
	{
		if ( delta == 0 )
			return WalletResult.Fail( "err.economy.bad_amount", balance: target.Wallet );

		var before = target.Wallet;
		var next = Math.Clamp( (long)target.Wallet + delta, 0, int.MaxValue );
		target.Wallet = (int)next;
		var applied = target.Wallet - before;
		SaveAndReplicate( target );

		var data = BuildPayload( null, applied, before, target.Wallet, "admin" );
		logger.Write( "money.admin_give", $"Admin adjusted {target.Name} wallet by {applied:+#;-#;0} ({before} → {target.Wallet})",
			actor,
			target: CharacterActor( target ),
			payload: data );

		if ( applied > 0 )
			RecordGainAndCheckAlert( target, applied );

		return WalletResult.Success( target.Wallet );
	}

	/// <summary>
	/// Transfer tokens from <paramref name="sender"/> to the player they are looking at within give range.
	/// </summary>
	public WalletResult TryPayLookedAt( PlayerContext sender, int amount )
	{
		if ( !sender.HasCharacter )
			return WalletResult.Fail( "err.command.no_character" );

		if ( amount <= 0 )
			return WalletResult.Fail( "err.economy.bad_amount", balance: sender.Character!.Wallet );

		var mine = pawns.Get( sender.Connection );
		if ( mine is null || !mine.IsValid() || mine.IsObserver )
			return WalletResult.Fail( "err.command.no_pawn" );

		var targetPawn = PawnLook.Find( sender.Server.Scene, mine, inventory.Settings.GiveRange );
		var targetConn = targetPawn?.GameObject.Network.Owner;
		var targetCtx = targetConn is not null ? sender.Server.Resolve( targetConn ) : null;
		if ( targetCtx is null || !targetCtx.HasCharacter || targetCtx.Connection == sender.Connection )
			return WalletResult.Fail( "err.economy.no_pay_target" );

		return TryTransfer( sender, targetCtx, amount );
	}

	/// <summary>
	/// Transfer <paramref name="amount"/> tokens directly between two active characters.
	/// </summary>
	public WalletResult TryTransfer( PlayerContext sender, PlayerContext target, int amount )
	{
		if ( !sender.HasCharacter || !target.HasCharacter )
			return WalletResult.Fail( "err.command.no_character" );

		if ( sender.Character!.Id == target.Character!.Id )
			return WalletResult.Fail( "err.command.self" );

		if ( amount <= 0 )
			return WalletResult.Fail( "err.economy.bad_amount", balance: sender.Character.Wallet );

		if ( sender.Character.Wallet < amount )
		{
			return WalletResult.Fail( "err.economy.insufficient_funds", new Dictionary<string, string>
			{
				["Needed"] = amount.ToString(),
				["Balance"] = sender.Character.Wallet.ToString()
			}, sender.Character.Wallet );
		}

		if ( (long)target.Character.Wallet + amount > int.MaxValue )
			return WalletResult.Fail( "err.economy.overflow", balance: sender.Character.Wallet );

		var senderBefore = sender.Character.Wallet;
		var targetBefore = target.Character.Wallet;

		sender.Character.Wallet -= amount;
		target.Character.Wallet += amount;

		SaveAndReplicate( sender.Character );
		SaveAndReplicate( target.Character );

		logger.Write( "money.transfer", $"{sender.Character.Name} gave {amount} tokens to {target.Character.Name}",
			sender.Actor,
			target: target.Actor,
			payload: new Dictionary<string, object?>
			{
				["amount"] = amount,
				["senderBefore"] = senderBefore,
				["senderAfter"] = sender.Character.Wallet,
				["targetBefore"] = targetBefore,
				["targetAfter"] = target.Character.Wallet
			} );

		if ( target.Connection.IsActive )
		{
			notify( target.Connection, "ui.economy.received", new Dictionary<string, string>
			{
				["Amount"] = amount.ToString()
			} );
		}

		return WalletResult.Success( sender.Character.Wallet, "ui.economy.paid", new Dictionary<string, string>
		{
			["Amount"] = amount.ToString()
		} );
	}

	/// <summary>
	/// Withdraw <paramref name="amount"/> tokens from the caller's wallet into a physical currency item in inventory.
	/// Deducts before awaiting persistence and refunds automatically if the inventory cannot hold the item.
	/// </summary>
	public async Task<WalletResult> TryWithdrawToItem( PlayerContext ctx, int amount )
	{
		if ( !ctx.HasCharacter )
			return WalletResult.Fail( "err.command.no_character" );

		var character = ctx.Character!;
		if ( amount <= 0 )
			return WalletResult.Fail( "err.economy.bad_amount", balance: character.Wallet );

		var currencyDef = FindCurrencyItem();
		if ( currencyDef is null )
			return WalletResult.Fail( "err.economy.no_currency_item", balance: character.Wallet );

		if ( character.Wallet < amount )
		{
			return WalletResult.Fail( "err.economy.insufficient_funds", new Dictionary<string, string>
			{
				["Needed"] = amount.ToString(),
				["Balance"] = character.Wallet.ToString()
			}, character.Wallet );
		}

		// Reserve funds up front so concurrent RPCs cannot double-withdraw.
		var before = character.Wallet;
		character.Wallet -= amount;

		var data = new Dictionary<string, string> { [CurrencyBehavior.AmountKey] = amount.ToString() };
		var giveResult = await inventory.GiveItem( character, currencyDef.Id, 1, ctx.Actor, data );
		if ( !giveResult.Ok )
		{
			character.Wallet += amount;
			return WalletResult.Fail( giveResult.MessageKey ?? "err.inventory.full", giveResult.Args, character.Wallet );
		}

		SaveAndReplicate( character );
		logger.Write( "money.withdraw", $"{character.Name} withdrew {amount} tokens as {currencyDef.Id}",
			ctx.Actor,
			payload: new Dictionary<string, object?>
			{
				["amount"] = amount,
				["before"] = before,
				["after"] = character.Wallet,
				["item"] = currencyDef.Id,
				["instance"] = giveResult.Item?.Id
			} );

		return WalletResult.Success( character.Wallet, "ui.economy.withdrew", new Dictionary<string, string>
		{
			["Amount"] = amount.ToString()
		} );
	}

	/// <summary>
	/// Deposit tokens from a physical currency item back into the character's wallet.
	/// </summary>
	public WalletResult TryDepositFromItem( PlayerContext ctx, int amount, Guid itemInstanceId )
	{
		if ( !ctx.HasCharacter )
			return WalletResult.Fail( "err.command.no_character" );

		return TryAdd( ctx.Character!, amount, "deposit", ctx.Actor, "money.deposit",
			new Dictionary<string, object?> { ["instance"] = itemInstanceId },
			trackGainAlert: false );
	}

	ItemDefinition? FindCurrencyItem()
	{
		if ( !string.IsNullOrWhiteSpace( Settings.CurrencyItemId ) )
		{
			var explicitDef = items.Get( Settings.CurrencyItemId );
			if ( explicitDef is not null )
				return explicitDef;
		}

		return items.All.FirstOrDefault( d => string.Equals( d.Behavior, CurrencyBehavior.BehaviorName, StringComparison.OrdinalIgnoreCase ) );
	}

	void SaveAndReplicate( CharacterRecord character )
	{
		_ = persistence.SaveCharacter( character );

		foreach ( var (connId, active) in characters.Active )
		{
			if ( active.Id != character.Id )
				continue;

			var session = accounts.Sessions.FirstOrDefault( s => s.Connection.Id == connId );
			if ( session is not null && session.Connection.IsActive )
				sendBalance( session.Connection, character.Wallet );
		}
	}

	void RecordGainAndCheckAlert( CharacterRecord target, int amount )
	{
		if ( Settings.HourlyGainAlertThreshold <= 0 || amount <= 0 )
			return;

		var now = clock();
		var steamId = target.OwnerSteamId;
		if ( !hourlyGains.TryGetValue( steamId, out var queue ) )
		{
			queue = new Queue<(float, int)>();
			hourlyGains[steamId] = queue;
		}

		queue.Enqueue( (now, amount) );
		while ( queue.Count > 0 && now - queue.Peek().Time > HourSeconds )
			queue.Dequeue();

		var total = 0;
		foreach ( var entry in queue )
			total += entry.Amount;

		if ( total < Settings.HourlyGainAlertThreshold )
			return;

		if ( lastAlertAt.TryGetValue( steamId, out var previous ) && now - previous < AlertCooldownSeconds )
			return;

		lastAlertAt[steamId] = now;
		logger.Write( "money.gain_alert", $"Account {steamId} ({target.Name}) gained {total} tokens within 1 hour (threshold {Settings.HourlyGainAlertThreshold})",
			target: CharacterActor( target ),
			payload: new Dictionary<string, object?>
			{
				["steamId"] = steamId,
				["hourlyTotal"] = total,
				["threshold"] = Settings.HourlyGainAlertThreshold
			} );

		foreach ( var session in accounts.Sessions )
		{
			if ( !session.Connection.IsActive || !hasPermission( session, "nexus.admin.logs" ) )
				continue;

			notify( session.Connection, "ui.admin.money_alert", new Dictionary<string, string>
			{
				["Name"] = target.Name,
				["Amount"] = total.ToString()
			} );
		}
	}

	static Dictionary<string, object?> BuildPayload( Dictionary<string, object?>? extra, int delta, int before, int after, string reason )
	{
		var data = extra is not null ? new Dictionary<string, object?>( extra ) : new Dictionary<string, object?>();
		data["delta"] = delta;
		data["before"] = before;
		data["after"] = after;
		data["reason"] = reason;
		return data;
	}

	static LogActor CharacterActor( CharacterRecord c ) => new()
	{
		SteamId = c.OwnerSteamId,
		CharacterId = c.Id,
		Name = c.Name
	};
}
