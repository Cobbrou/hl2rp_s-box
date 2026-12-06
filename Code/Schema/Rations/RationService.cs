#nullable enable

using System;
using System.Globalization;
using System.Threading.Tasks;
using Nexus.HL2.Identity;
using Nexus.HL2.Items;
using Nexus.Items;

namespace Nexus.HL2.Rations;

/// <summary>
/// Pure C# host service for Combine ration distribution (docs/04-mecaniques.md §4.4).
/// Validates physical CID possession, civil status, cooldown (per character and per CID) and inventory space,
/// then issues a status-scaled <c>RationPackage</c>.
/// </summary>
public sealed class RationService
{
	public const string LastRationDataKey = "hl2.last_ration_at";

	public const string ReducedRationItemId = "hl2.ration_reduced";
	public const string StandardRationItemId = "hl2.ration_standard";
	public const string LoyalistRationItemId = "hl2.ration_loyalist";

	readonly Dictionary<string, DateTime> lastByCid = new( StringComparer.Ordinal );

	public readonly struct RationGrant
	{
		public string ItemId { get; init; }
		public int Tokens { get; init; }
		public CivilStatus Status { get; init; }
		public string StatusLabelKey { get; init; }
	}

	public static RationGrant? GetGrant( CivilStatus status ) => status switch
	{
		CivilStatus.Anticitizen => null,
		CivilStatus.Suspect => new RationGrant
		{
			ItemId = ReducedRationItemId,
			Tokens = 5,
			Status = status,
			StatusLabelKey = CivilStatusEvaluator.GetLabelKey( status )
		},
		CivilStatus.Loyalist => new RationGrant
		{
			ItemId = LoyalistRationItemId,
			Tokens = 30,
			Status = status,
			StatusLabelKey = CivilStatusEvaluator.GetLabelKey( status )
		},
		CivilStatus.RecognizedCollaborator => new RationGrant
		{
			ItemId = LoyalistRationItemId,
			Tokens = 45,
			Status = status,
			StatusLabelKey = CivilStatusEvaluator.GetLabelKey( status )
		},
		_ => new RationGrant
		{
			ItemId = StandardRationItemId,
			Tokens = 15,
			Status = status,
			StatusLabelKey = CivilStatusEvaluator.GetLabelKey( status )
		}
	};

	public async Task<(bool Ok, string? MessageKey, Dictionary<string, string>? Args)> TryDispense( PlayerContext ctx, RationDispenser dispenser )
	{
		if ( !ctx.HasCharacter || ctx.Server.Inventory is null || ctx.Server.Items is null )
			return (false, "err.command.no_character", null);

		var character = ctx.Character!;
		var cidItem = CidSystem.FindCarriedCid( ctx.Server.Inventory, character );
		var cidNumber = cidItem?.GetData( "number" );
		if ( cidItem is null || string.IsNullOrWhiteSpace( cidNumber ) )
			return (false, "err.hl2.ration.no_cid", null);

		var status = CivilStatusEvaluator.Evaluate( character );
		var grant = GetGrant( status );
		if ( grant is null )
		{
			ctx.Server.Logger?.Write( "hl2.ration.refused", $"Ration refused for {character.Name} (CID #{cidNumber}): {status}",
				ctx.Actor,
				payload: new Dictionary<string, object?> { ["cid"] = cidNumber, ["status"] = status.ToString(), ["dispenser"] = dispenser.DispenserId } );
			return (false, "err.hl2.ration.anticitizen", null);
		}

		var now = DateTime.UtcNow;
		var cooldown = TimeSpan.FromSeconds( Math.Max( 1f, dispenser.CooldownSeconds ) );
		var remaining = GetRemainingCooldown( character, cidNumber, now, cooldown );
		if ( remaining > TimeSpan.Zero )
		{
			ctx.Server.Logger?.Write( "hl2.ration.cooldown", $"Ration cooldown active for {character.Name} (CID #{cidNumber}, {FormatRemaining( remaining )} left)",
				ctx.Actor,
				payload: new Dictionary<string, object?> { ["cid"] = cidNumber, ["remainingSeconds"] = (int)Math.Ceiling( remaining.TotalSeconds ) } );

			return (false, "err.hl2.ration.cooldown", new Dictionary<string, string>
			{
				["Remaining"] = FormatRemaining( remaining )
			} );
		}

		if ( !ctx.Server.Inventory.HasFreeSpace( character, grant.Value.ItemId ) )
			return (false, "err.inventory.full", null);

		var itemData = new Dictionary<string, string>
		{
			[RationPackageBehavior.TokensDataKey] = grant.Value.Tokens.ToString( CultureInfo.InvariantCulture ),
			[RationPackageBehavior.StatusDataKey] = grant.Value.StatusLabelKey,
			["cid"] = cidNumber
		};

		var give = await ctx.Server.Inventory.GiveItem( character, grant.Value.ItemId, 1, ctx.Actor, itemData );
		if ( !give.Ok )
			return (false, give.MessageKey ?? "err.inventory.full", give.Args );

		character.Data[LastRationDataKey] = now.ToString( "O", CultureInfo.InvariantCulture );
		lastByCid[cidNumber] = now;
		if ( ctx.Server.Persistence is not null )
			await ctx.Server.Persistence.SaveCharacter( character );

		if ( DatafileSystem.Current is { } dfSys )
		{
			var statusName = Language.GetPhrase( grant.Value.StatusLabelKey[1..] );
			await dfSys.Service.AppendSystemEntry( ctx.Server, character, "ration",
				Language.GetPhrase( "hl2.datafile.ration_entry", new Dictionary<string, object>
				{
					["Status"] = string.IsNullOrEmpty( statusName ) ? status.ToString() : statusName
				} ) );
		}

		ctx.Server.Logger?.Write( "hl2.ration.dispensed", $"Dispensed {grant.Value.ItemId} ({grant.Value.Tokens} tokens, status {status}) to {character.Name} (CID #{cidNumber})",
			ctx.Actor,
			payload: new Dictionary<string, object?>
			{
				["cid"] = cidNumber,
				["status"] = status.ToString(),
				["item"] = grant.Value.ItemId,
				["tokens"] = grant.Value.Tokens,
				["dispenser"] = dispenser.DispenserId
			} );

		return (true, "hl2.ration.dispensed", new Dictionary<string, string>
		{
			["Status"] = grant.Value.StatusLabelKey
		} );
	}

	/// <summary>
	/// Deliver items and tokens after a <see cref="RationPackageBehavior"/> item has been consumed and removed.
	/// </summary>
	public async Task DeliverContents( PlayerContext ctx, ItemDefinition definition, ItemInstance instance )
	{
		if ( !ctx.HasCharacter || ctx.Server.Inventory is null )
			return;

		var character = ctx.Character!;
		var tokens = RationPackageBehavior.ResolveTokens( instance, definition );
		if ( tokens > 0 && ctx.Server.Wallet is not null )
		{
			ctx.Server.Wallet.TryAdd( character, tokens, "ration", ctx.Actor, "money.ration",
				new Dictionary<string, object?> { ["rationItem"] = definition.Id, ["instance"] = instance.Id } );
		}

		var contents = RationPackageBehavior.ParseItems( definition );
		foreach ( var (itemId, qty) in contents )
		{
			var give = await ctx.Server.Inventory.GiveItem( character, itemId, qty, ctx.Actor );
			if ( !give.Ok && give.MessageKey is not null )
				ctx.Notify( give.MessageKey, give.Args );
		}

		ctx.Server.Logger?.Write( "hl2.ration.opened", $"{character.Name} opened {definition.Id} (+{tokens} tokens)",
			ctx.Actor,
			payload: new Dictionary<string, object?>
			{
				["item"] = definition.Id,
				["instance"] = instance.Id,
				["tokens"] = tokens,
				["contents"] = contents.Select( c => $"{c.ItemId}:{c.Quantity}" ).ToList()
			} );
	}

	TimeSpan GetRemainingCooldown( Characters.CharacterRecord character, string cidNumber, DateTime now, TimeSpan cooldown )
	{
		var remaining = TimeSpan.Zero;

		if ( character.Data.TryGetValue( LastRationDataKey, out var raw )
			&& DateTime.TryParse( raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var lastChar ) )
		{
			var rem = cooldown - (now - lastChar);
			if ( rem > remaining )
				remaining = rem;
		}

		if ( lastByCid.TryGetValue( cidNumber, out var lastCid ) )
		{
			var rem = cooldown - (now - lastCid);
			if ( rem > remaining )
				remaining = rem;
		}

		return remaining;
	}

	static string FormatRemaining( TimeSpan remaining )
	{
		var totalSeconds = Math.Max( 1, (int)Math.Ceiling( remaining.TotalSeconds ) );
		var hours = totalSeconds / 3600;
		var minutes = (totalSeconds % 3600) / 60;
		var seconds = totalSeconds % 60;

		if ( hours > 0 )
			return $"{hours} h {minutes:D2} min";
		if ( minutes > 0 )
			return $"{minutes} min {seconds:D2} s";
		return $"{seconds} s";
	}
}
