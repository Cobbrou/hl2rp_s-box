#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Items;
using Nexus.Items.Behaviors;
using Nexus.Persistence;
using Nexus.Player;

namespace Nexus.Inventory;

/// <summary>
/// Host-only domain service owning all loaded grid inventories, item mutations, duplication detection,
/// viewer subscriptions and persistence (docs/04-mecaniques.md §3, docs/05-architecture.md §3).
/// </summary>
public sealed class InventoryService
{
	/// <summary>
	/// Sentinel location recorded in <see cref="instanceLocations"/> while an item rests on the ground.
	/// </summary>
	public static readonly Guid WorldLocationId = new( "ffffffff-ffff-ffff-ffff-ffffffffffff" );

	readonly IPersistenceProvider persistence;
	readonly NexusLogger logger;
	readonly ItemRegistry items;
	readonly ItemBehaviorRegistry behaviors;
	readonly AccountService accounts;
	readonly CharacterService characters;
	readonly Func<IEnumerable<IItemHooks>> itemHooks;
	readonly Func<IEnumerable<IInventoryHooks>> inventoryHooks;
	readonly Func<AccountSession, string, bool> hasPermission;
	readonly Action<Connection, string, Dictionary<string, string>?> notify;
	readonly Action<Connection, InventorySnapshot> sendSnapshot;
	readonly Action<Connection> sendCloseSecondary;
	readonly Action<Connection> sendClear;

	readonly Dictionary<Guid, InventoryRecord> loaded = new();
	readonly HashSet<Guid> dirty = new();
	readonly Dictionary<Guid, string> titles = new();
	readonly Dictionary<Guid, HashSet<Guid>> viewers = new();
	readonly Dictionary<Guid, Guid> primaryByConnection = new();
	readonly Dictionary<Guid, Guid> secondaryByConnection = new();

	/// <summary>
	/// Global live tracking of every loaded item instance GUID → its current inventory (or <see cref="WorldLocationId"/>).
	/// Seeing the same GUID in two places raises <c>item.duplicate_detected</c> (docs/08-administration.md §6).
	/// </summary>
	readonly Dictionary<Guid, Guid> instanceLocations = new();

	public InventorySettings Settings { get; }

	/// <summary>
	/// Optional host callback set by the world-container service to verify a player is still in range of a container.
	/// Return null if allowed, or an error key if out of range / locked.
	/// </summary>
	public Func<PlayerContext, Guid, string?>? ValidateExternalAccess { get; set; }

	/// <summary>
	/// Optional host callback for validating secondary access to another character's inventory (e.g. searching/confiscation).
	/// </summary>
	public Func<PlayerContext, Guid, string?>? ValidateCharacterSearchAccess { get; set; }

	/// <summary>
	/// Optional host callback fired when a player's equipped weapon changes (used by pawn weapon state).
	/// </summary>
	public Action<PlayerContext, ItemInstance?>? OnEquippedWeaponChanged { get; set; }

	/// <summary>
	/// Optional host callback invoked when a player requests dropping an item onto the ground.
	/// </summary>
	public Func<PlayerContext, Guid, Guid, InventoryResult>? HandleDrop { get; set; }

	public InventoryService(
		IPersistenceProvider persistence,
		NexusLogger logger,
		ItemRegistry items,
		ItemBehaviorRegistry behaviors,
		InventorySettings settings,
		AccountService accounts,
		CharacterService characters,
		Func<IEnumerable<IItemHooks>> itemHooks,
		Func<IEnumerable<IInventoryHooks>> inventoryHooks,
		Func<AccountSession, string, bool> hasPermission,
		Action<Connection, string, Dictionary<string, string>?> notify,
		Action<Connection, InventorySnapshot> sendSnapshot,
		Action<Connection> sendCloseSecondary,
		Action<Connection> sendClear )
	{
		this.persistence = persistence;
		this.logger = logger;
		this.items = items;
		this.behaviors = behaviors;
		Settings = settings;
		this.accounts = accounts;
		this.characters = characters;
		this.itemHooks = itemHooks;
		this.inventoryHooks = inventoryHooks;
		this.hasPermission = hasPermission;
		this.notify = notify;
		this.sendSnapshot = sendSnapshot;
		this.sendCloseSecondary = sendCloseSecondary;
		this.sendClear = sendClear;
	}

	/// <summary>
	/// Load or create a character's primary inventory (and any nested bags inside it), then subscribe the player.
	/// </summary>
	public async Task AttachPlayer( PlayerContext ctx )
	{
		var character = ctx.Character;
		if ( character is null )
			return;

		var inv = await EnsureCharacterInventory( character );
		var connId = ctx.Connection.Id;

		primaryByConnection[connId] = inv.Id;
		AddViewer( inv.Id, connId );
		PushSnapshot( ctx.Connection, inv, isPrimary: true );

		// Reapply any previously equipped weapon on spawn.
		var equipped = FindEquippedWeapon( inv );
		OnEquippedWeaponChanged?.Invoke( ctx, equipped );

		foreach ( var hook in inventoryHooks() )
		{
			try
			{
				await hook.OnPrimaryInventoryAttached( ctx, inv );
			}
			catch ( Exception e )
			{
				logger.Write( "inventory.hook_error", $"OnPrimaryInventoryAttached of {hook.GetType().Name} failed: {e.Message}", ctx.Actor );
			}
		}
	}

	/// <summary>
	/// Detach a connection (returning to menu or disconnecting): save its inventories and drop viewer links.
	/// </summary>
	public async Task DetachPlayer( Connection connection, CharacterRecord? character )
	{
		var connId = connection.Id;
		CloseSecondary( connection, sendRpc: connection.IsActive );

		if ( primaryByConnection.Remove( connId, out var primaryId ) )
		{
			RemoveViewer( primaryId, connId );
			await SaveInventoryTree( primaryId );

			// Unload the character inventory if nobody else (e.g. searching staff/PC) is viewing it.
			if ( !HasViewers( primaryId ) )
				UnloadInventoryTree( primaryId );
		}

		if ( connection.IsActive )
			sendClear( connection );
	}

	/// <summary>
	/// Load a character's inventory (or create a fresh one if <see cref="CharacterRecord.InventoryId"/> is empty).
	/// </summary>
	public async Task<InventoryRecord> EnsureCharacterInventory( CharacterRecord character )
	{
		if ( character.InventoryId is { } existingId )
		{
			var existing = await GetOrLoad( existingId );
			if ( existing is not null )
			{
				titles[existing.Id] = "ui.inventory.title";
				return existing;
			}
		}

		var created = new InventoryRecord
		{
			Id = character.InventoryId ?? Guid.NewGuid(),
			Owner = new InventoryOwner { Type = InventoryOwnerType.Character, Id = character.Id.ToString() },
			Width = Math.Max( 1, Settings.DefaultWidth ),
			Height = Math.Max( 1, Settings.DefaultHeight )
		};

		character.InventoryId = created.Id;
		loaded[created.Id] = created;
		titles[created.Id] = "ui.inventory.title";
		dirty.Add( created.Id );

		await persistence.SaveCharacter( character );
		await persistence.SaveInventory( created );
		dirty.Remove( created.Id );
		return created;
	}

	/// <summary>
	/// Load or register an existing inventory (e.g. a world container or nested bag) into memory.
	/// </summary>
	public async Task<InventoryRecord?> GetOrLoad( Guid inventoryId )
	{
		if ( loaded.TryGetValue( inventoryId, out var cached ) )
			return cached;

		var record = await persistence.LoadInventory( inventoryId );
		if ( record is null )
			return null;

		loaded[record.Id] = record;
		RegisterAllInstances( record );
		await LoadNestedContainers( record, new HashSet<Guid> { record.Id } );
		return record;
	}

	/// <summary>
	/// Create and persist a brand-new inventory for a world container or portable bag.
	/// </summary>
	public InventoryRecord CreateInventory( InventoryOwner owner, int width, int height, string titleKey )
	{
		var record = new InventoryRecord
		{
			Id = Guid.NewGuid(),
			Owner = owner,
			Width = Math.Max( 1, width ),
			Height = Math.Max( 1, height )
		};

		loaded[record.Id] = record;
		titles[record.Id] = titleKey;
		dirty.Add( record.Id );
		return record;
	}

	public InventoryRecord? GetLoaded( Guid inventoryId ) => loaded.TryGetValue( inventoryId, out var inv ) ? inv : null;

	public Guid? GetPrimaryId( Connection connection ) => primaryByConnection.TryGetValue( connection.Id, out var id ) ? id : null;

	public Guid? GetSecondaryId( Connection connection ) => secondaryByConnection.TryGetValue( connection.Id, out var id ) ? id : null;

	/// <summary>
	/// Re-send the player's currently open inventories (primary and secondary, if any).
	/// </summary>
	public void RefreshPlayer( Connection connection )
	{
		if ( primaryByConnection.TryGetValue( connection.Id, out var primaryId ) && loaded.TryGetValue( primaryId, out var primary ) )
			PushSnapshot( connection, primary, isPrimary: true );

		if ( secondaryByConnection.TryGetValue( connection.Id, out var secondaryId ) && loaded.TryGetValue( secondaryId, out var secondary ) )
			PushSnapshot( connection, secondary, isPrimary: false );
	}

	/// <summary>
	/// Open a secondary inventory (bag or world container) for <paramref name="ctx"/>.
	/// </summary>
	public bool OpenSecondary( PlayerContext ctx, Guid inventoryId, string titleKey )
	{
		if ( !loaded.TryGetValue( inventoryId, out var inv ) )
			return false;

		var connId = ctx.Connection.Id;
		if ( secondaryByConnection.TryGetValue( connId, out var previous ) && previous != inventoryId )
			RemoveViewer( previous, connId );

		titles[inventoryId] = titleKey;
		secondaryByConnection[connId] = inventoryId;
		AddViewer( inventoryId, connId );
		PushSnapshot( ctx.Connection, inv, isPrimary: false );
		return true;
	}

	/// <summary>
	/// Close any secondary inventory currently viewed by <paramref name="connection"/>.
	/// </summary>
	public void CloseSecondary( Connection connection, bool sendRpc = true )
	{
		var connId = connection.Id;
		if ( secondaryByConnection.Remove( connId, out var secondaryId ) )
			RemoveViewer( secondaryId, connId );

		if ( sendRpc && connection.IsActive )
			sendCloseSecondary( connection );
	}

	/// <summary>
	/// Close any secondary world containers or searched character inventories for players who walked too far away.
	/// Called periodically from NexusServer.
	/// </summary>
	public void ValidateOpenContainers( Func<Connection, PlayerContext?> resolve )
	{
		if ( secondaryByConnection.Count == 0 )
			return;

		foreach ( var (connId, invId) in secondaryByConnection.ToList() )
		{
			if ( !loaded.TryGetValue( invId, out var inv ) )
				continue;

			var session = accounts.Sessions.FirstOrDefault( s => s.Connection.Id == connId );
			if ( session is null )
			{
				secondaryByConnection.Remove( connId );
				RemoveViewer( invId, connId );
				continue;
			}

			var ctx = resolve( session.Connection );
			if ( ctx is null )
			{
				CloseSecondary( session.Connection );
				continue;
			}

			if ( inv.Owner.Type == InventoryOwnerType.Container && ValidateExternalAccess is not null )
			{
				if ( primaryByConnection.TryGetValue( connId, out var primaryId ) && IsNestedInside( primaryId, invId ) )
					continue;

				if ( ValidateExternalAccess( ctx, invId ) is not null )
					CloseSecondary( session.Connection );
			}
			else if ( inv.Owner.Type == InventoryOwnerType.Character && ValidateCharacterSearchAccess is not null )
			{
				if ( ValidateCharacterSearchAccess( ctx, invId ) is not null )
					CloseSecondary( session.Connection );
			}
		}
	}

	/// <summary>
	/// Create and insert <paramref name="quantity"/> units of <paramref name="definitionId"/> into a character's inventory.
	/// </summary>
	public async Task<InventoryResult> GiveItem(
		CharacterRecord target,
		string definitionId,
		int quantity,
		LogActor? actor,
		Dictionary<string, string>? initialData = null )
	{
		var definition = items.Get( definitionId );
		if ( definition is null )
			return InventoryResult.Fail( "err.item.unknown", new() { ["Item"] = definitionId } );

		if ( quantity < 1 )
			return InventoryResult.Fail( "err.item.bad_quantity" );

		var inv = await EnsureCharacterInventory( target );
		var (w, h) = InventoryGrid.GetSize( definition );
		var remaining = quantity;
		var created = new List<ItemInstance>();

		// 1. Top up existing stacks when stackable and carrying no per-instance custom data.
		if ( definition.IsStackable() && (initialData is null || initialData.Count == 0) )
		{
			foreach ( var existing in inv.Items )
			{
				if ( remaining <= 0 )
					break;

				if ( !string.Equals( existing.Definition, definition.Id, StringComparison.OrdinalIgnoreCase ) )
					continue;
				if ( existing.Data.Count > 0 || existing.Quantity >= definition.MaxStack )
					continue;

				var add = Math.Min( remaining, definition.MaxStack - existing.Quantity );
				existing.Quantity += add;
				remaining -= add;
			}
		}

		// 2. Place remaining units in new grid slots.
		var behavior = behaviors.Get( definition.Behavior );
		while ( remaining > 0 )
		{
			if ( !InventoryGrid.FindFreeSlot( inv, items, w, h, out var x, out var y ) )
				break;

			var stackQty = definition.IsStackable() ? Math.Min( remaining, definition.MaxStack ) : 1;
			var instance = new ItemInstance
			{
				Id = Guid.NewGuid(),
				Definition = definition.Id,
				X = x,
				Y = y,
				Quantity = stackQty
			};

			if ( initialData is not null )
			{
				foreach ( var (k, v) in initialData )
					instance.Data[k] = v;
			}

			behavior?.OnCreated( instance, definition );
			inv.Items.Add( instance );
			created.Add( instance );
			RegisterInstanceLocation( instance.Id, inv.Id, "give", actor );
			remaining -= stackQty;
		}

		var given = quantity - remaining;
		if ( given <= 0 )
			return InventoryResult.Fail( "err.inventory.full" );

		MarkDirtyAndReplicate( inv );
		logger.Write( "item.give", $"Gave {given}x {definition.Id} to {target.Name}", actor,
			target: new LogActor { SteamId = target.OwnerSteamId, CharacterId = target.Id, Name = target.Name },
			payload: new Dictionary<string, object?>
			{
				["item"] = definition.Id,
				["quantity"] = given,
				["inventoryId"] = inv.Id,
				["instances"] = created.Select( c => c.Id ).ToList()
			} );

		if ( remaining > 0 )
		{
			return InventoryResult.Success( "ui.inventory.partial_fit", new()
			{
				["Given"] = given.ToString(),
				["Requested"] = quantity.ToString(),
				["Item"] = definition.DisplayName
			}, created.FirstOrDefault() );
		}

		return InventoryResult.Success( item: created.FirstOrDefault() );
	}

	/// <summary>
	/// Move an item inside an inventory or transfer it between two open inventories (with stacking and cycle checks).
	/// </summary>
	public InventoryResult TryMove( PlayerContext ctx, Guid fromInvId, Guid itemId, Guid toInvId, int targetX, int targetY )
	{
		if ( !ctx.HasCharacter )
			return InventoryResult.Fail( "err.command.no_character" );

		var accessError = CheckAccess( ctx, fromInvId ) ?? CheckAccess( ctx, toInvId );
		if ( accessError is not null )
			return InventoryResult.Fail( accessError );

		if ( !loaded.TryGetValue( fromInvId, out var from ) || !loaded.TryGetValue( toInvId, out var to ) )
			return InventoryResult.Fail( "err.inventory.not_found" );

		var item = from.Items.FirstOrDefault( i => i.Id == itemId );
		if ( item is null )
			return InventoryResult.Fail( "err.item.not_found" );

		var definition = items.Get( item.Definition );
		var (w, h) = InventoryGrid.GetSize( definition );

		// Forbid placing a bag inside itself or inside any descendant bag.
		if ( fromInvId != toInvId && WouldCreateCycle( item, toInvId ) )
			return InventoryResult.Fail( "err.inventory.cycle" );

		// Veto hooks.
		foreach ( var hook in inventoryHooks() )
		{
			var veto = hook.CanMoveItem( ctx, item, from, to );
			if ( !string.IsNullOrEmpty( veto ) )
				return InventoryResult.Fail( veto );
		}

		// Try stacking onto an identical stackable item at the target cell.
		var targetItem = InventoryGrid.GetItemAt( to, items, targetX, targetY );
		if ( targetItem is not null
			&& targetItem.Id != item.Id
			&& definition is not null
			&& definition.IsStackable()
			&& string.Equals( targetItem.Definition, item.Definition, StringComparison.OrdinalIgnoreCase )
			&& item.Data.Count == 0
			&& targetItem.Data.Count == 0
			&& targetItem.Quantity < definition.MaxStack )
		{
			var transfer = Math.Min( item.Quantity, definition.MaxStack - targetItem.Quantity );
			targetItem.Quantity += transfer;
			item.Quantity -= transfer;

			if ( item.Quantity <= 0 )
			{
				from.Items.Remove( item );
				UnregisterInstanceLocation( item.Id );
			}

			MarkDirtyAndReplicate( from );
			if ( to.Id != from.Id )
				MarkDirtyAndReplicate( to );

			LogMove( ctx, item, from.Id, to.Id, transfer );
			return InventoryResult.Success();
		}

		var ignore = fromInvId == toInvId ? item.Id : (Guid?)null;
		if ( !InventoryGrid.CanPlace( to, items, targetX, targetY, w, h, ignore ) )
			return InventoryResult.Fail( "err.inventory.no_space" );

		if ( fromInvId != toInvId )
		{
			if ( definition is not null )
			{
				var ownerCtx = ResolveInventoryOwnerContext( ctx, from );
				if ( ownerCtx is not null )
				{
					var behavior = behaviors.Get( definition.Behavior );
					behavior?.OnRemoved( BuildItemContext( ownerCtx, from, item, definition ) );
				}
			}

			from.Items.Remove( item );
			item.X = targetX;
			item.Y = targetY;
			to.Items.Add( item );
			MoveInstanceLocation( item.Id, from.Id, to.Id, ctx.Actor );

			MarkDirtyAndReplicate( from );
			MarkDirtyAndReplicate( to );
			LogMove( ctx, item, from.Id, to.Id, item.Quantity );

			foreach ( var hook in inventoryHooks() )
				hook.OnItemTransferred( ctx, item, from.Id, to.Id );
		}
		else
		{
			item.X = targetX;
			item.Y = targetY;
			MarkDirtyAndReplicate( from );
			LogMove( ctx, item, from.Id, to.Id, item.Quantity );
		}

		return InventoryResult.Success();
	}

	/// <summary>
	/// Execute a behavior action (use, equip, unequip, reload, open, show…) on an item inside an accessible inventory.
	/// </summary>
	public InventoryResult TryExecuteAction( PlayerContext ctx, Guid inventoryId, Guid itemId, string actionId )
	{
		if ( !ctx.HasCharacter )
			return InventoryResult.Fail( "err.command.no_character" );

		var accessError = CheckAccess( ctx, inventoryId );
		if ( accessError is not null )
			return InventoryResult.Fail( accessError );

		if ( !loaded.TryGetValue( inventoryId, out var inv ) )
			return InventoryResult.Fail( "err.inventory.not_found" );

		var item = inv.Items.FirstOrDefault( i => i.Id == itemId );
		if ( item is null )
			return InventoryResult.Fail( "err.item.not_found" );

		var definition = items.Get( item.Definition );
		if ( definition is null )
			return InventoryResult.Fail( "err.item.unknown", new() { ["Item"] = item.Definition } );

		var behavior = behaviors.Get( definition.Behavior );
		if ( behavior is null )
			return InventoryResult.Fail( "err.item.unknown_action" );

		var itemCtx = BuildItemContext( ctx, inv, item, definition );

		foreach ( var hook in itemHooks() )
		{
			var veto = hook.CanExecuteItemAction( itemCtx, actionId );
			if ( !string.IsNullOrEmpty( veto ) )
				return InventoryResult.Fail( veto );
		}

		var result = behavior.Execute( itemCtx, actionId );
		if ( !result.Ok )
			return InventoryResult.Fail( result.MessageKey ?? "err.generic", result.Args );

		if ( result.Consumed )
		{
			item.Quantity--;
			if ( item.Quantity <= 0 )
			{
				behavior.OnRemoved( itemCtx );
				inv.Items.Remove( item );
				UnregisterInstanceLocation( item.Id );
			}
		}

		if ( result.Modified || result.Consumed )
			MarkDirtyAndReplicate( inv );

		if ( result.OpenInventoryId is { } openId )
			OpenSecondary( ctx, openId, definition.DisplayName );

		logger.Write( result.Consumed ? "item.consume" : "item.use",
			$"{ctx.Character!.Name} ran '{actionId}' on {definition.Id}",
			ctx.Actor,
			payload: new Dictionary<string, object?>
			{
				["item"] = definition.Id,
				["instance"] = item.Id,
				["action"] = actionId,
				["inventoryId"] = inv.Id,
				["consumed"] = result.Consumed
			} );

		foreach ( var hook in itemHooks() )
			hook.OnItemActionExecuted( itemCtx, actionId, result );

		return InventoryResult.Success( result.MessageKey, result.Args, item, result.OpenInventoryId );
	}

	/// <summary>
	/// Hand an item directly to another player looked at within <see cref="InventorySettings.GiveRange"/>.
	/// </summary>
	public async Task<InventoryResult> TryGiveToLookedAt( PlayerContext ctx, Guid inventoryId, Guid itemId )
	{
		if ( !ctx.HasCharacter )
			return InventoryResult.Fail( "err.command.no_character" );

		var pawns = ctx.Server.Pawns;
		var mine = pawns?.Get( ctx.Connection );
		if ( mine is null )
			return InventoryResult.Fail( "err.command.no_pawn" );

		var targetPawn = PawnLook.Find( ctx.Server.Scene, mine, Settings.GiveRange );
		var targetConn = targetPawn?.GameObject.Network.Owner;
		var targetCtx = targetConn is not null ? ctx.Server.Resolve( targetConn ) : null;
		if ( targetCtx is null || !targetCtx.HasCharacter || targetCtx.Connection == ctx.Connection )
			return InventoryResult.Fail( "err.inventory.no_give_target" );

		var accessError = CheckAccess( ctx, inventoryId );
		if ( accessError is not null )
			return InventoryResult.Fail( accessError );

		if ( !loaded.TryGetValue( inventoryId, out var from ) )
			return InventoryResult.Fail( "err.inventory.not_found" );

		var item = from.Items.FirstOrDefault( i => i.Id == itemId );
		if ( item is null )
			return InventoryResult.Fail( "err.item.not_found" );

		var definition = items.Get( item.Definition );
		var (w, h) = InventoryGrid.GetSize( definition );
		var to = await EnsureCharacterInventory( targetCtx.Character! );

		if ( WouldCreateCycle( item, to.Id ) )
			return InventoryResult.Fail( "err.inventory.cycle" );

		if ( !InventoryGrid.FindFreeSlot( to, items, w, h, out var tx, out var ty ) )
			return InventoryResult.Fail( "err.inventory.target_full" );

		foreach ( var hook in inventoryHooks() )
		{
			var veto = hook.CanMoveItem( ctx, item, from, to );
			if ( !string.IsNullOrEmpty( veto ) )
				return InventoryResult.Fail( veto );
		}

		if ( definition is not null )
			behaviors.Get( definition.Behavior )?.OnRemoved( BuildItemContext( ctx, from, item, definition ) );

		// If the giver had this bag open as secondary, close it.
		if ( item.GetData( ContainerBehavior.InnerInventoryKey ) is { } innerRaw
			&& Guid.TryParse( innerRaw, out var innerId )
			&& secondaryByConnection.TryGetValue( ctx.Connection.Id, out var openSec )
			&& openSec == innerId )
		{
			CloseSecondary( ctx.Connection );
		}

		from.Items.Remove( item );
		item.X = tx;
		item.Y = ty;
		to.Items.Add( item );
		MoveInstanceLocation( item.Id, from.Id, to.Id, ctx.Actor );

		MarkDirtyAndReplicate( from );
		MarkDirtyAndReplicate( to );

		logger.Write( "item.transfer",
			$"{ctx.Character!.Name} gave {item.Quantity}x {item.Definition} to {targetCtx.Character!.Name}",
			ctx.Actor,
			target: targetCtx.Actor,
			payload: new Dictionary<string, object?>
			{
				["item"] = item.Definition,
				["instance"] = item.Id,
				["quantity"] = item.Quantity,
				["from"] = from.Id,
				["to"] = to.Id
			} );

		foreach ( var hook in inventoryHooks() )
			hook.OnItemTransferred( ctx, item, from.Id, to.Id );

		var itemLabel = definition?.DisplayName ?? item.Definition;
		targetCtx.Notify( "ui.inventory.received_item", new() { ["Item"] = itemLabel } );
		return InventoryResult.Success( "ui.inventory.gave_item", new() { ["Item"] = itemLabel } );
	}

	/// <summary>
	/// Remove an item from an accessible inventory so it can be spawned as a physical world item.
	/// Marks the instance's location as <see cref="WorldLocationId"/> to preserve duplication tracking.
	/// </summary>
	public InventoryResult TryTakeForWorldDrop( PlayerContext ctx, Guid inventoryId, Guid itemId, out ItemInstance? taken )
	{
		taken = null;
		if ( !ctx.HasCharacter )
			return InventoryResult.Fail( "err.command.no_character" );

		var accessError = CheckAccess( ctx, inventoryId );
		if ( accessError is not null )
			return InventoryResult.Fail( accessError );

		if ( !loaded.TryGetValue( inventoryId, out var inv ) )
			return InventoryResult.Fail( "err.inventory.not_found" );

		var item = inv.Items.FirstOrDefault( i => i.Id == itemId );
		if ( item is null )
			return InventoryResult.Fail( "err.item.not_found" );

		var definition = items.Get( item.Definition );
		if ( definition is not null )
			behaviors.Get( definition.Behavior )?.OnRemoved( BuildItemContext( ctx, inv, item, definition ) );

		// Close bag if the dropper had it open.
		if ( item.GetData( ContainerBehavior.InnerInventoryKey ) is { } innerRaw
			&& Guid.TryParse( innerRaw, out var innerId )
			&& secondaryByConnection.TryGetValue( ctx.Connection.Id, out var openSec )
			&& openSec == innerId )
		{
			CloseSecondary( ctx.Connection );
		}

		inv.Items.Remove( item );
		MoveInstanceLocation( item.Id, inv.Id, WorldLocationId, ctx.Actor );
		MarkDirtyAndReplicate( inv );

		taken = item;
		return InventoryResult.Success( item: item );
	}

	/// <summary>
	/// Insert an item instance picked up from the world into the player's primary inventory, preserving its GUID and data.
	/// </summary>
	public async Task<InventoryResult> TryInsertFromWorld( PlayerContext ctx, ItemInstance worldItem )
	{
		if ( !ctx.HasCharacter )
			return InventoryResult.Fail( "err.command.no_character" );

		var inv = await EnsureCharacterInventory( ctx.Character! );
		var definition = items.Get( worldItem.Definition );
		var (w, h) = InventoryGrid.GetSize( definition );

		if ( !InventoryGrid.FindFreeSlot( inv, items, w, h, out var x, out var y ) )
			return InventoryResult.Fail( "err.inventory.full" );

		worldItem.X = x;
		worldItem.Y = y;
		inv.Items.Add( worldItem );
		MoveInstanceLocation( worldItem.Id, WorldLocationId, inv.Id, ctx.Actor );

		// If the item is a bag, make sure its nested inventory is loaded in memory.
		if ( worldItem.GetData( ContainerBehavior.InnerInventoryKey ) is { } innerRaw && Guid.TryParse( innerRaw, out var innerId ) )
			await GetOrLoad( innerId );

		MarkDirtyAndReplicate( inv );
		return InventoryResult.Success( item: worldItem );
	}

	/// <summary>
	/// Register an item spawned directly in the world (e.g. persistent item on startup) for duplication tracking.
	/// </summary>
	public void TrackWorldInstance( Guid instanceId, LogActor? actor = null )
	{
		RegisterInstanceLocation( instanceId, WorldLocationId, "world_spawn", actor );
	}

	/// <summary>
	/// Stop tracking a world item that was cleaned up / destroyed.
	/// </summary>
	public void UntrackWorldInstance( Guid instanceId )
	{
		if ( instanceLocations.TryGetValue( instanceId, out var loc ) && loc == WorldLocationId )
			instanceLocations.Remove( instanceId );
	}

	/// <summary>
	/// Return the first item matching <paramref name="predicate"/> in <paramref name="character"/>'s loaded
	/// primary inventory (and optionally inside any loaded nested bags).
	/// </summary>
	public ItemInstance? FindFirstItem( CharacterRecord character, Func<ItemInstance, bool> predicate, bool includeNestedBags = true )
	{
		if ( character.InventoryId is not { } rootId || !loaded.TryGetValue( rootId, out var root ) )
			return null;

		return FindFirstRecursive( root, predicate, includeNestedBags, new HashSet<Guid> { root.Id } );
	}

	ItemInstance? FindFirstRecursive( InventoryRecord inv, Func<ItemInstance, bool> predicate, bool includeNestedBags, HashSet<Guid> visited )
	{
		foreach ( var item in inv.Items )
		{
			if ( predicate( item ) )
				return item;
		}

		if ( !includeNestedBags )
			return null;

		foreach ( var item in inv.Items )
		{
			if ( item.GetData( ContainerBehavior.InnerInventoryKey ) is not { } raw || !Guid.TryParse( raw, out var innerId ) )
				continue;

			if ( !visited.Add( innerId ) || !loaded.TryGetValue( innerId, out var inner ) )
				continue;

			var found = FindFirstRecursive( inner, predicate, true, visited );
			if ( found is not null )
				return found;
		}

		return null;
	}

	/// <summary>
	/// Remove <paramref name="quantity"/> units of a specific item instance from the caller's primary inventory.
	/// Used by vendors and server-side item consumption.
	/// </summary>
	public InventoryResult TryRemoveFromPrimary( PlayerContext ctx, Guid itemId, int quantity = 1 )
	{
		if ( !ctx.HasCharacter )
			return InventoryResult.Fail( "err.command.no_character" );

		if ( quantity < 1 )
			return InventoryResult.Fail( "err.item.bad_quantity" );

		if ( !primaryByConnection.TryGetValue( ctx.Connection.Id, out var primaryId ) || !loaded.TryGetValue( primaryId, out var inv ) )
			return InventoryResult.Fail( "err.inventory.not_found" );

		var item = inv.Items.FirstOrDefault( i => i.Id == itemId );
		if ( item is null )
			return InventoryResult.Fail( "err.item.not_found" );

		if ( item.Quantity < quantity )
			return InventoryResult.Fail( "err.item.bad_quantity" );

		var definition = items.Get( item.Definition );
		if ( item.Quantity == quantity )
		{
			if ( definition is not null )
				behaviors.Get( definition.Behavior )?.OnRemoved( BuildItemContext( ctx, inv, item, definition ) );

			if ( item.GetData( ContainerBehavior.InnerInventoryKey ) is { } innerRaw
				&& Guid.TryParse( innerRaw, out var innerId )
				&& secondaryByConnection.TryGetValue( ctx.Connection.Id, out var openSec )
				&& openSec == innerId )
			{
				CloseSecondary( ctx.Connection );
			}

			inv.Items.Remove( item );
			UnregisterInstanceLocation( item.Id );
		}
		else
		{
			item.Quantity -= quantity;
		}

		MarkDirtyAndReplicate( inv );
		return InventoryResult.Success( item: item );
	}

	/// <summary>
	/// Check whether <paramref name="character"/>'s loaded primary inventory has room for <paramref name="definitionId"/>.
	/// </summary>
	public bool HasFreeSpace( CharacterRecord character, string definitionId )
	{
		if ( character.InventoryId is not { } rootId || !loaded.TryGetValue( rootId, out var inv ) )
			return false;

		var def = items.Get( definitionId );
		var (w, h) = InventoryGrid.GetSize( def );
		return InventoryGrid.FindFreeSlot( inv, items, w, h, out _, out _ );
	}

	/// <summary>
	/// Return the equipped weapon (if any) in <paramref name="connection"/>'s primary inventory.
	/// </summary>
	public (ItemInstance Instance, ItemDefinition Definition)? GetEquippedWeapon( Connection connection )
	{
		if ( !primaryByConnection.TryGetValue( connection.Id, out var primaryId ) || !loaded.TryGetValue( primaryId, out var inv ) )
			return null;

		var equipped = FindEquippedWeapon( inv );
		if ( equipped is null )
			return null;

		var def = items.Get( equipped.Definition );
		return def is null ? null : (equipped, def);
	}

	/// <summary>
	/// Force-unequip any equipped weapon in <paramref name="ctx"/>'s primary inventory (e.g. when handcuffed or knocked out).
	/// </summary>
	public void ForceUnequipWeapon( PlayerContext ctx )
	{
		if ( !primaryByConnection.TryGetValue( ctx.Connection.Id, out var primaryId ) || !loaded.TryGetValue( primaryId, out var inv ) )
			return;

		var equipped = FindEquippedWeapon( inv );
		if ( equipped is null )
			return;

		equipped.RemoveData( WeaponBehavior.EquippedKey );
		OnEquippedWeaponChanged?.Invoke( ctx, null );
		MarkDirtyAndReplicate( inv );
	}

	/// <summary>
	/// Host-driven removal of every item of <paramref name="ctx"/>'s primary inventory (and loaded nested bags) that
	/// <paramref name="shouldDrop"/> selects, ready to be spawned on the ground (death drop). A selected bag keeps its
	/// contents. Instances are moved to <see cref="WorldLocationId"/> so duplication tracking stays consistent.
	/// </summary>
	public List<ItemInstance> TakeForDeathDrop( PlayerContext ctx, Func<ItemDefinition?, ItemInstance, bool> shouldDrop )
	{
		var taken = new List<ItemInstance>();
		if ( !primaryByConnection.TryGetValue( ctx.Connection.Id, out var primaryId ) || !loaded.TryGetValue( primaryId, out var root ) )
			return taken;

		var visited = new HashSet<Guid>();
		var queue = new Queue<InventoryRecord>();
		queue.Enqueue( root );

		while ( queue.Count > 0 )
		{
			var inv = queue.Dequeue();
			if ( !visited.Add( inv.Id ) )
				continue;

			var changed = false;
			foreach ( var item in inv.Items.ToList() )
			{
				var definition = items.Get( item.Definition );
				var innerId = item.GetData( ContainerBehavior.InnerInventoryKey ) is { } raw && Guid.TryParse( raw, out var parsed ) ? parsed : (Guid?)null;

				if ( !shouldDrop( definition, item ) )
				{
					// Kept bag: look inside it too.
					if ( innerId is { } keptInner && loaded.TryGetValue( keptInner, out var inner ) )
						queue.Enqueue( inner );
					continue;
				}

				if ( definition is not null )
					behaviors.Get( definition.Behavior )?.OnRemoved( BuildItemContext( ctx, inv, item, definition ) );

				if ( innerId is { } droppedInner && secondaryByConnection.TryGetValue( ctx.Connection.Id, out var openSec ) && openSec == droppedInner )
					CloseSecondary( ctx.Connection );

				item.RemoveData( WeaponBehavior.EquippedKey );
				inv.Items.Remove( item );
				MoveInstanceLocation( item.Id, inv.Id, WorldLocationId, ctx.Actor );
				taken.Add( item );
				changed = true;
			}

			if ( changed )
				MarkDirtyAndReplicate( inv );
		}

		return taken;
	}

	PlayerContext? ResolveInventoryOwnerContext( PlayerContext fallback, InventoryRecord inv )
	{
		if ( primaryByConnection.TryGetValue( fallback.Connection.Id, out var myPrimary ) && inv.Id == myPrimary )
			return fallback;

		if ( inv.Owner.Type == InventoryOwnerType.Character && Guid.TryParse( inv.Owner.Id, out var charId ) )
		{
			var active = characters.FindActiveById( charId );
			if ( active is not null )
			{
				var ownerSession = accounts.Sessions.FirstOrDefault( s => s.Connection.Id == active.Value.ConnectionId );
				if ( ownerSession is not null )
					return fallback.Server.Resolve( ownerSession.Connection );
			}
		}

		return null;
	}

	/// <summary>
	/// Consume 1 round from the player's currently equipped weapon (if it uses ammo) and replicate.
	/// </summary>
	public bool TryConsumeEquippedAmmo( Connection connection, out int remainingAmmo )
	{
		remainingAmmo = 0;
		if ( !primaryByConnection.TryGetValue( connection.Id, out var primaryId ) || !loaded.TryGetValue( primaryId, out var inv ) )
			return false;

		var equipped = FindEquippedWeapon( inv );
		if ( equipped is null )
			return false;

		var def = items.Get( equipped.Definition );
		if ( def is null )
			return false;

		var clipSize = def.GetIntParam( "clipSize" );
		if ( clipSize <= 0 )
			return true; // Melee / no-ammo weapon.

		var current = equipped.GetInt( WeaponBehavior.AmmoKey );
		if ( current <= 0 )
			return false;

		remainingAmmo = current - 1;
		equipped.SetData( WeaponBehavior.AmmoKey, remainingAmmo.ToString() );
		MarkDirtyAndReplicate( inv );
		return true;
	}

	/// <summary>
	/// Flush every modified inventory to persistence. Called on autosave and shutdown.
	/// </summary>
	public async Task SaveDirty()
	{
		foreach ( var id in dirty.ToList() )
		{
			if ( !loaded.TryGetValue( id, out var inv ) )
			{
				dirty.Remove( id );
				continue;
			}

			try
			{
				await persistence.SaveInventory( inv );
				dirty.Remove( id );
			}
			catch ( Exception e )
			{
				logger.Write( "inventory.save_failed", $"Failed to save inventory {id}: {e.Message}" );
			}
		}
	}

	ItemContext BuildItemContext( PlayerContext ctx, InventoryRecord inv, ItemInstance item, ItemDefinition definition )
	{
		return new ItemContext( ctx, inv.Id, item, definition, inv.Items )
		{
			EnsureInnerInventory = EnsureBagInventory,
			OnEquippedWeaponChanged = OnEquippedWeaponChanged
		};
	}

	Guid EnsureBagInventory( ItemInstance bagItem, int width, int height )
	{
		if ( bagItem.GetData( ContainerBehavior.InnerInventoryKey ) is { } raw && Guid.TryParse( raw, out var existingId ) )
		{
			if ( loaded.ContainsKey( existingId ) )
				return existingId;
		}

		var inner = CreateInventory(
			new InventoryOwner { Type = InventoryOwnerType.Container, Id = bagItem.Id.ToString() },
			width,
			height,
			items.Get( bagItem.Definition )?.DisplayName ?? "ui.inventory.container" );

		bagItem.SetData( ContainerBehavior.InnerInventoryKey, inner.Id.ToString() );
		return inner.Id;
	}

	string? CheckAccess( PlayerContext ctx, Guid inventoryId )
	{
		var connId = ctx.Connection.Id;
		if ( primaryByConnection.TryGetValue( connId, out var primaryId ) && primaryId == inventoryId )
			return null;

		if ( secondaryByConnection.TryGetValue( connId, out var secondaryId ) && secondaryId == inventoryId )
		{
			if ( loaded.TryGetValue( inventoryId, out var secInv ) )
			{
				if ( secInv.Owner.Type == InventoryOwnerType.Container )
				{
					// World containers need distance/lock check; portable bags must still be reachable from primary.
					if ( IsNestedInside( primaryId, inventoryId ) )
						return null;

					if ( ValidateExternalAccess is not null )
						return ValidateExternalAccess( ctx, inventoryId );
				}
				else if ( secInv.Owner.Type == InventoryOwnerType.Character && ValidateCharacterSearchAccess is not null )
				{
					return ValidateCharacterSearchAccess( ctx, inventoryId );
				}
			}

			return null;
		}

		return "err.inventory.no_access";
	}

	bool IsNestedInside( Guid rootInventoryId, Guid candidateId )
	{
		if ( rootInventoryId == Guid.Empty )
			return false;

		var visited = new HashSet<Guid>();
		var stack = new Stack<Guid>();
		stack.Push( rootInventoryId );

		while ( stack.Count > 0 )
		{
			var current = stack.Pop();
			if ( !visited.Add( current ) || !loaded.TryGetValue( current, out var inv ) )
				continue;

			foreach ( var item in inv.Items )
			{
				if ( item.GetData( ContainerBehavior.InnerInventoryKey ) is not { } raw || !Guid.TryParse( raw, out var childId ) )
					continue;

				if ( childId == candidateId )
					return true;

				stack.Push( childId );
			}
		}

		return false;
	}

	bool WouldCreateCycle( ItemInstance movingItem, Guid targetInventoryId )
	{
		if ( movingItem.GetData( ContainerBehavior.InnerInventoryKey ) is not { } raw || !Guid.TryParse( raw, out var innerId ) )
			return false;

		return innerId == targetInventoryId || IsNestedInside( innerId, targetInventoryId );
	}

	ItemInstance? FindEquippedWeapon( InventoryRecord inv )
	{
		return inv.Items.FirstOrDefault( i => i.GetBool( WeaponBehavior.EquippedKey ) );
	}

	async Task LoadNestedContainers( InventoryRecord parent, HashSet<Guid> visited )
	{
		foreach ( var item in parent.Items )
		{
			if ( item.GetData( ContainerBehavior.InnerInventoryKey ) is not { } raw || !Guid.TryParse( raw, out var childId ) )
				continue;

			if ( !visited.Add( childId ) || loaded.ContainsKey( childId ) )
				continue;

			var child = await persistence.LoadInventory( childId );
			if ( child is null )
				continue;

			loaded[child.Id] = child;
			RegisterAllInstances( child );
			await LoadNestedContainers( child, visited );
		}
	}

	async Task SaveInventoryTree( Guid rootId )
	{
		foreach ( var id in CollectTree( rootId ) )
		{
			if ( !dirty.Contains( id ) || !loaded.TryGetValue( id, out var inv ) )
				continue;

			try
			{
				await persistence.SaveInventory( inv );
				dirty.Remove( id );
			}
			catch ( Exception e )
			{
				logger.Write( "inventory.save_failed", $"Failed to save inventory {id}: {e.Message}" );
			}
		}
	}

	void UnloadInventoryTree( Guid rootId )
	{
		foreach ( var id in CollectTree( rootId ) )
		{
			if ( HasViewers( id ) )
				continue;

			if ( loaded.Remove( id, out var inv ) )
			{
				foreach ( var item in inv.Items )
				{
					if ( instanceLocations.TryGetValue( item.Id, out var loc ) && loc == id )
						instanceLocations.Remove( item.Id );
				}
			}
		}
	}

	List<Guid> CollectTree( Guid rootId )
	{
		var order = new List<Guid>();
		var visited = new HashSet<Guid>();
		var stack = new Stack<Guid>();
		stack.Push( rootId );

		while ( stack.Count > 0 )
		{
			var current = stack.Pop();
			if ( !visited.Add( current ) )
				continue;

			order.Add( current );
			if ( !loaded.TryGetValue( current, out var inv ) )
				continue;

			foreach ( var item in inv.Items )
			{
				if ( item.GetData( ContainerBehavior.InnerInventoryKey ) is { } raw && Guid.TryParse( raw, out var childId ) )
					stack.Push( childId );
			}
		}

		return order;
	}

	void RegisterAllInstances( InventoryRecord inv )
	{
		foreach ( var item in inv.Items )
			RegisterInstanceLocation( item.Id, inv.Id, "load", null );
	}

	void RegisterInstanceLocation( Guid instanceId, Guid locationId, string context, LogActor? actor )
	{
		if ( instanceLocations.TryGetValue( instanceId, out var existing ) && existing != locationId )
		{
			AlertDuplicate( instanceId, existing, locationId, context, actor );
		}

		instanceLocations[instanceId] = locationId;
	}

	void MoveInstanceLocation( Guid instanceId, Guid expectedFrom, Guid toLocation, LogActor? actor )
	{
		if ( instanceLocations.TryGetValue( instanceId, out var existing ) && existing != expectedFrom && existing != toLocation )
		{
			AlertDuplicate( instanceId, existing, toLocation, "move", actor );
		}

		instanceLocations[instanceId] = toLocation;
	}

	void UnregisterInstanceLocation( Guid instanceId )
	{
		instanceLocations.Remove( instanceId );
	}

	void AlertDuplicate( Guid instanceId, Guid firstLocation, Guid secondLocation, string context, LogActor? actor )
	{
		logger.Write( "item.duplicate_detected",
			$"Duplicate item instance {instanceId} detected during {context} (locations: {firstLocation} and {secondLocation})",
			actor,
			payload: new Dictionary<string, object?>
			{
				["instance"] = instanceId,
				["firstLocation"] = firstLocation,
				["secondLocation"] = secondLocation,
				["context"] = context
			} );

		// Alert online staff immediately (docs/08-administration.md §6).
		foreach ( var session in accounts.Sessions )
		{
			if ( session.Connection.IsActive && hasPermission( session, "nexus.admin.logs" ) )
			{
				notify( session.Connection, "ui.admin.duplicate_alert", new Dictionary<string, string>
				{
					["Instance"] = instanceId.ToString()[..8]
				} );
			}
		}
	}

	void MarkDirtyAndReplicate( InventoryRecord inv )
	{
		dirty.Add( inv.Id );

		if ( !viewers.TryGetValue( inv.Id, out var subs ) || subs.Count == 0 )
			return;

		foreach ( var connId in subs.ToList() )
		{
			var session = accounts.Sessions.FirstOrDefault( s => s.Connection.Id == connId );
			if ( session is null || !session.Connection.IsActive )
			{
				subs.Remove( connId );
				continue;
			}

			var isPrimary = primaryByConnection.TryGetValue( connId, out var pId ) && pId == inv.Id;
			PushSnapshot( session.Connection, inv, isPrimary );
		}
	}

	void PushSnapshot( Connection connection, InventoryRecord inv, bool isPrimary )
	{
		var snapshot = new InventorySnapshot
		{
			Id = inv.Id,
			TitleKey = titles.TryGetValue( inv.Id, out var title ) ? title : "ui.inventory.title",
			Width = inv.Width,
			Height = inv.Height,
			IsPrimary = isPrimary,
			Items = inv.Items.Select( i => i.Copy() ).ToList()
		};

		sendSnapshot( connection, snapshot );
	}

	void AddViewer( Guid inventoryId, Guid connectionId )
	{
		if ( !viewers.TryGetValue( inventoryId, out var set ) )
		{
			set = new HashSet<Guid>();
			viewers[inventoryId] = set;
		}
		set.Add( connectionId );
	}

	void RemoveViewer( Guid inventoryId, Guid connectionId )
	{
		if ( viewers.TryGetValue( inventoryId, out var set ) )
		{
			set.Remove( connectionId );
			if ( set.Count == 0 )
				viewers.Remove( inventoryId );
		}
	}

	bool HasViewers( Guid inventoryId ) => viewers.TryGetValue( inventoryId, out var set ) && set.Count > 0;

	void LogMove( PlayerContext ctx, ItemInstance item, Guid fromId, Guid toId, int quantity )
	{
		var type = fromId == toId ? "item.move" : "item.transfer";
		logger.Write( type,
			$"{ctx.Character!.Name} moved {quantity}x {item.Definition} ({fromId} -> {toId})",
			ctx.Actor,
			payload: new Dictionary<string, object?>
			{
				["item"] = item.Definition,
				["instance"] = item.Id,
				["quantity"] = quantity,
				["from"] = fromId,
				["to"] = toId,
				["x"] = item.X,
				["y"] = item.Y
			} );
	}
}
