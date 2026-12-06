#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Inventory;
using Nexus.Items;
using Nexus.Persistence;
using Nexus.Player;

namespace Nexus.Economy;

/// <summary>
/// Host-only service managing world vendors, finite stock, automatic restocking, faction/permission/hook
/// restrictions and buy/sell transactions (docs/04-mecaniques.md §5.3).
/// </summary>
public sealed class VendorService
{
	const int MaxBuyQuantity = 20;

	readonly Scene scene;
	readonly WorldStateService worldState;
	readonly NexusLogger logger;
	readonly VendorRegistry vendors;
	readonly ItemRegistry items;
	readonly AccountService accounts;
	readonly CharacterService characters;
	readonly InventoryService inventory;
	readonly WalletService wallet;
	readonly PawnService pawns;
	readonly Func<IEnumerable<IVendorHooks>> vendorHooks;
	readonly Func<float> clock;
	readonly Action<Connection, VendorSnapshot> sendSnapshot;
	readonly Action<Connection> sendClose;

	readonly Dictionary<string, LiveVendor> live = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<Guid, string> openByConnection = new();

	sealed class LiveVendor
	{
		public WorldVendor Component { get; init; } = null!;
		public VendorDefinition Definition { get; init; } = null!;
		public WorldVendorState Persisted { get; init; } = null!;
		public Dictionary<string, int> Stock { get; } = new( StringComparer.OrdinalIgnoreCase );
		public Dictionary<string, float> LastRestockAt { get; } = new( StringComparer.OrdinalIgnoreCase );
	}

	public VendorService(
		Scene scene,
		WorldStateService worldState,
		NexusLogger logger,
		VendorRegistry vendors,
		ItemRegistry items,
		AccountService accounts,
		CharacterService characters,
		InventoryService inventory,
		WalletService wallet,
		PawnService pawns,
		Func<IEnumerable<IVendorHooks>> vendorHooks,
		Func<float> clock,
		Action<Connection, VendorSnapshot> sendSnapshot,
		Action<Connection> sendClose )
	{
		this.scene = scene;
		this.worldState = worldState;
		this.logger = logger;
		this.vendors = vendors;
		this.items = items;
		this.accounts = accounts;
		this.characters = characters;
		this.inventory = inventory;
		this.wallet = wallet;
		this.pawns = pawns;
		this.vendorHooks = vendorHooks;
		this.clock = clock;
		this.sendSnapshot = sendSnapshot;
		this.sendClose = sendClose;
	}

	/// <summary>
	/// Bind every <see cref="WorldVendor"/> in the scene to its definition and persisted stock.
	/// </summary>
	public async Task Load()
	{
		var state = worldState.State;
		var stateDirty = false;
		var now = clock();

		foreach ( var component in scene.GetAll<WorldVendor>() )
		{
			if ( string.IsNullOrWhiteSpace( component.VendorId ) )
			{
				logger.Write( "content.invalid", $"WorldVendor on '{component.GameObject.Name}' has no VendorId, skipped" );
				continue;
			}

			var definition = vendors.Get( component.DefinitionId );
			if ( definition is null )
			{
				logger.Write( "content.invalid", $"WorldVendor '{component.VendorId}' references unknown DefinitionId '{component.DefinitionId}', skipped" );
				continue;
			}

			if ( live.ContainsKey( component.VendorId ) )
			{
				logger.Write( "content.invalid", $"Duplicate WorldVendor ID '{component.VendorId}' on '{component.GameObject.Name}', skipped" );
				continue;
			}

			var persisted = state.Vendors.FirstOrDefault( v => string.Equals( v.Id, component.VendorId, StringComparison.OrdinalIgnoreCase ) );
			if ( persisted is null )
			{
				persisted = new WorldVendorState { Id = component.VendorId };
				state.Vendors.Add( persisted );
				stateDirty = true;
			}

			var entry = new LiveVendor
			{
				Component = component,
				Definition = definition,
				Persisted = persisted
			};

			foreach ( var offer in definition.Items )
			{
				if ( offer.MaxStock < 0 )
					continue;

				var stored = persisted.Stock.FirstOrDefault( s => string.Equals( s.Definition, offer.ItemId, StringComparison.OrdinalIgnoreCase ) );
				if ( stored is null )
				{
					stored = new WorldVendorStockState { Definition = offer.ItemId, Qty = offer.MaxStock };
					persisted.Stock.Add( stored );
					stateDirty = true;
				}
				else if ( stored.Qty > offer.MaxStock )
				{
					stored.Qty = offer.MaxStock;
					stateDirty = true;
				}

				entry.Stock[offer.ItemId] = Math.Max( 0, stored.Qty );
				entry.LastRestockAt[offer.ItemId] = now;
			}

			live[component.VendorId] = entry;
		}

		if ( stateDirty )
			await worldState.SaveNow();
	}

	/// <summary>
	/// Restock finite vendor items on schedule and close panels for players who walked away.
	/// </summary>
	public void Tick( Func<Connection, PlayerContext?> resolve )
	{
		var now = clock();
		var restocked = new List<LiveVendor>();

		foreach ( var vendor in live.Values )
		{
			var vendorChanged = false;
			foreach ( var offer in vendor.Definition.Items )
			{
				if ( offer.MaxStock < 0 || offer.RestockIntervalSeconds <= 0f || offer.RestockAmount <= 0 )
					continue;

				if ( !vendor.Stock.TryGetValue( offer.ItemId, out var current ) || current >= offer.MaxStock )
				{
					vendor.LastRestockAt[offer.ItemId] = now;
					continue;
				}

				var last = vendor.LastRestockAt.GetValueOrDefault( offer.ItemId, now );
				if ( now - last < offer.RestockIntervalSeconds )
					continue;

				var updated = Math.Min( offer.MaxStock, current + offer.RestockAmount );
				SetStock( vendor, offer.ItemId, updated );
				vendor.LastRestockAt[offer.ItemId] = now;
				vendorChanged = true;
			}

			if ( vendorChanged )
				restocked.Add( vendor );
		}

		if ( restocked.Count > 0 )
		{
			worldState.MarkDirty();
			foreach ( var v in restocked )
				RefreshViewers( v, resolve );
		}

		ValidateOpenVendors( resolve );
	}

	public string? TryOpen( PlayerContext ctx, WorldVendor component )
	{
		if ( !ctx.HasCharacter )
			return "err.command.no_character";

		if ( !live.TryGetValue( component.VendorId, out var vendor ) )
			return "err.vendor.not_found";

		var error = ValidateAccess( ctx, vendor );
		if ( error is not null )
			return error;

		openByConnection[ctx.Connection.Id] = vendor.Component.VendorId;
		sendSnapshot( ctx.Connection, BuildSnapshot( ctx, vendor ) );
		return null;
	}

	public void Close( Connection connection, bool sendRpc = true )
	{
		if ( openByConnection.Remove( connection.Id ) && sendRpc && connection.IsActive )
			sendClose( connection );
	}

	public void Forget( Connection connection )
	{
		openByConnection.Remove( connection.Id );
	}

	public async Task<(bool Ok, string? MessageKey, Dictionary<string, string>? Args)> TryBuy( PlayerContext ctx, string vendorId, string itemId, int quantity )
	{
		if ( !ctx.HasCharacter )
			return (false, "err.command.no_character", null);

		if ( quantity < 1 || quantity > MaxBuyQuantity )
			return (false, "err.item.bad_quantity", new() { ["Max"] = MaxBuyQuantity.ToString() } );

		if ( !openByConnection.TryGetValue( ctx.Connection.Id, out var openId )
			|| !string.Equals( openId, vendorId, StringComparison.OrdinalIgnoreCase )
			|| !live.TryGetValue( vendorId, out var vendor ) )
		{
			return (false, "err.vendor.not_open", null);
		}

		var accessError = ValidateAccess( ctx, vendor );
		if ( accessError is not null )
		{
			Close( ctx.Connection );
			return (false, accessError, null);
		}

		var offer = vendor.Definition.FindEntry( itemId );
		var itemDef = items.Get( itemId );
		if ( offer is null || itemDef is null || offer.BuyPrice <= 0 )
			return (false, "err.vendor.not_sold", null);

		if ( offer.MaxStock >= 0 )
		{
			var stock = vendor.Stock.GetValueOrDefault( offer.ItemId, 0 );
			if ( stock < quantity )
				return (false, "err.vendor.out_of_stock", null);
		}

		var totalCostLong = (long)offer.BuyPrice * quantity;
		if ( totalCostLong <= 0 || totalCostLong > int.MaxValue )
			return (false, "err.economy.bad_amount", null);

		var totalCost = (int)totalCostLong;
		var character = ctx.Character!;
		if ( character.Wallet < totalCost )
		{
			return (false, "err.economy.insufficient_funds", new Dictionary<string, string>
			{
				["Needed"] = totalCost.ToString(),
				["Balance"] = character.Wallet.ToString()
			} );
		}

		if ( !inventory.HasFreeSpace( character, itemDef.Id ) )
			return (false, "err.inventory.full", null);

		var spend = wallet.TrySpend( character, totalCost, "vendor_buy", ctx.Actor, "money.vendor_buy",
			new Dictionary<string, object?>
			{
				["vendor"] = vendor.Component.VendorId,
				["definition"] = vendor.Definition.Id,
				["item"] = itemDef.Id,
				["quantity"] = quantity
			} );
		if ( !spend.Ok )
			return (false, spend.MessageKey ?? "err.economy.insufficient_funds", spend.Args );

		var give = await inventory.GiveItem( character, itemDef.Id, quantity, ctx.Actor );
		if ( !give.Ok )
		{
			// Refund if inventory filled up during the transaction.
			wallet.TryAdd( character, totalCost, "vendor_refund", ctx.Actor, "money.add", trackGainAlert: false );
			return (false, give.MessageKey ?? "err.inventory.full", give.Args );
		}

		if ( offer.MaxStock >= 0 )
		{
			var nextStock = Math.Max( 0, vendor.Stock.GetValueOrDefault( offer.ItemId, 0 ) - quantity );
			SetStock( vendor, offer.ItemId, nextStock );
			await worldState.SaveNow();
		}

		RefreshViewers( vendor, ctx.Server.Resolve );
		return (true, "ui.vendor.bought", new Dictionary<string, string>
		{
			["Qty"] = quantity.ToString(),
			["Item"] = itemDef.DisplayName,
			["Price"] = totalCost.ToString()
		} );
	}

	public async Task<(bool Ok, string? MessageKey, Dictionary<string, string>? Args)> TrySell( PlayerContext ctx, string vendorId, Guid itemInstanceId )
	{
		if ( !ctx.HasCharacter )
			return (false, "err.command.no_character", null);

		if ( !openByConnection.TryGetValue( ctx.Connection.Id, out var openId )
			|| !string.Equals( openId, vendorId, StringComparison.OrdinalIgnoreCase )
			|| !live.TryGetValue( vendorId, out var vendor ) )
		{
			return (false, "err.vendor.not_open", null);
		}

		var accessError = ValidateAccess( ctx, vendor );
		if ( accessError is not null )
		{
			Close( ctx.Connection );
			return (false, accessError, null);
		}

		var primaryId = inventory.GetPrimaryId( ctx.Connection );
		var primary = primaryId is { } id ? inventory.GetLoaded( id ) : null;
		var item = primary?.Items.FirstOrDefault( i => i.Id == itemInstanceId );
		if ( item is null )
			return (false, "err.item.not_found", null);

		var offer = vendor.Definition.FindEntry( item.Definition );
		var itemDef = items.Get( item.Definition );
		if ( offer is null || itemDef is null || offer.SellPrice <= 0 )
			return (false, "err.vendor.not_bought", null);

		var remove = inventory.TryRemoveFromPrimary( ctx, itemInstanceId, 1 );
		if ( !remove.Ok )
			return (false, remove.MessageKey ?? "err.item.not_found", remove.Args );

		wallet.TryAdd( ctx.Character!, offer.SellPrice, "vendor_sell", ctx.Actor, "money.vendor_sell",
			new Dictionary<string, object?>
			{
				["vendor"] = vendor.Component.VendorId,
				["definition"] = vendor.Definition.Id,
				["item"] = itemDef.Id,
				["instance"] = itemInstanceId
			} );

		if ( offer.MaxStock >= 0 )
		{
			var nextStock = Math.Min( offer.MaxStock, vendor.Stock.GetValueOrDefault( offer.ItemId, 0 ) + 1 );
			SetStock( vendor, offer.ItemId, nextStock );
			await worldState.SaveNow();
		}

		RefreshViewers( vendor, ctx.Server.Resolve );
		return (true, "ui.vendor.sold", new Dictionary<string, string>
		{
			["Item"] = itemDef.DisplayName,
			["Price"] = offer.SellPrice.ToString()
		} );
	}

	string? ValidateAccess( PlayerContext ctx, LiveVendor vendor )
	{
		if ( !vendor.Component.IsValid() )
			return "err.vendor.not_found";

		var pawn = pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() || pawn.IsObserver )
			return "err.command.no_pawn";

		var maxRange = vendor.Component.InteractRange > 0f ? vendor.Component.InteractRange : inventory.Settings.InteractRange;
		if ( Vector3.DistanceBetween( pawn.EyePosition, vendor.Component.WorldPosition ) > maxRange + 24f )
			return "err.vendor.too_far";

		var character = ctx.Character!;
		if ( vendor.Definition.AllowedFactions.Count > 0
			&& !vendor.Definition.AllowedFactions.Any( f => string.Equals( f, character.Faction, StringComparison.OrdinalIgnoreCase ) ) )
		{
			return "err.vendor.faction_denied";
		}

		foreach ( var node in vendor.Definition.RequiredPermissions )
		{
			if ( !string.IsNullOrWhiteSpace( node ) && !ctx.Has( node ) )
				return "err.vendor.permission_denied";
		}

		foreach ( var hook in vendorHooks() )
		{
			var veto = hook.CanAccessVendor( ctx, vendor.Definition );
			if ( !string.IsNullOrEmpty( veto ) )
				return veto;
		}

		return null;
	}

	void ValidateOpenVendors( Func<Connection, PlayerContext?> resolve )
	{
		if ( openByConnection.Count == 0 )
			return;

		foreach ( var (connId, vendorId) in openByConnection.ToList() )
		{
			var session = accounts.Sessions.FirstOrDefault( s => s.Connection.Id == connId );
			if ( session is null || !session.Connection.IsActive )
			{
				openByConnection.Remove( connId );
				continue;
			}

			var ctx = resolve( session.Connection );
			if ( ctx is null || !ctx.HasCharacter || !live.TryGetValue( vendorId, out var vendor ) || ValidateAccess( ctx, vendor ) is not null )
				Close( session.Connection );
		}
	}

	void RefreshViewers( LiveVendor vendor, Func<Connection, PlayerContext?> resolve )
	{
		foreach ( var (connId, openId) in openByConnection.ToList() )
		{
			if ( !string.Equals( openId, vendor.Component.VendorId, StringComparison.OrdinalIgnoreCase ) )
				continue;

			var session = accounts.Sessions.FirstOrDefault( s => s.Connection.Id == connId );
			var ctx = session is not null ? resolve( session.Connection ) : null;
			if ( ctx is not null && ctx.HasCharacter && session!.Connection.IsActive )
				sendSnapshot( session.Connection, BuildSnapshot( ctx, vendor ) );
		}
	}

	VendorSnapshot BuildSnapshot( PlayerContext ctx, LiveVendor vendor )
	{
		var snapshot = new VendorSnapshot
		{
			VendorId = vendor.Component.VendorId,
			DefinitionId = vendor.Definition.Id,
			TitleKey = !string.IsNullOrEmpty( vendor.Component.DisplayName ) ? vendor.Component.DisplayName : vendor.Definition.DisplayName,
			DescriptionKey = vendor.Definition.Description
		};

		foreach ( var offer in vendor.Definition.Items )
		{
			if ( items.Get( offer.ItemId ) is null )
				continue;

			snapshot.Offers.Add( new VendorOfferSnapshot
			{
				ItemId = offer.ItemId,
				BuyPrice = offer.BuyPrice,
				SellPrice = offer.SellPrice,
				MaxStock = offer.MaxStock,
				Stock = offer.MaxStock < 0 ? -1 : vendor.Stock.GetValueOrDefault( offer.ItemId, 0 )
			} );
		}

		var primaryId = inventory.GetPrimaryId( ctx.Connection );
		var primary = primaryId is { } id ? inventory.GetLoaded( id ) : null;
		if ( primary is not null )
		{
			foreach ( var item in primary.Items )
			{
				var offer = vendor.Definition.FindEntry( item.Definition );
				if ( offer is null || offer.SellPrice <= 0 )
					continue;

				snapshot.Sellables.Add( new VendorSellableSnapshot
				{
					InstanceId = item.Id,
					ItemId = item.Definition,
					Quantity = item.Quantity,
					UnitSellPrice = offer.SellPrice
				} );
			}
		}

		return snapshot;
	}

	static void SetStock( LiveVendor vendor, string itemId, int qty )
	{
		vendor.Stock[itemId] = qty;
		var stored = vendor.Persisted.Stock.FirstOrDefault( s => string.Equals( s.Definition, itemId, StringComparison.OrdinalIgnoreCase ) );
		if ( stored is null )
		{
			vendor.Persisted.Stock.Add( new WorldVendorStockState { Definition = itemId, Qty = qty } );
		}
		else
		{
			stored.Qty = qty;
		}
	}
}
