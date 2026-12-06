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

namespace Nexus.Doors;

/// <summary>
/// Host-only service managing map doors, access policies (public, faction, assigned), physical keys,
/// override permissions (e.g. Civil Protection breaching) and persistence in <see cref="WorldStateService"/>
/// (docs/04-mecaniques.md §6, docs/06-modele-donnees.md §8).
/// </summary>
public sealed class DoorService
{
	const float KnockHearRange = 360f;

	readonly Scene scene;
	readonly WorldStateService worldState;
	readonly NexusLogger logger;
	readonly AccountService accounts;
	readonly ItemRegistry items;
	readonly InventoryService inventory;
	readonly PawnService pawns;
	readonly Func<IEnumerable<IDoorHooks>> doorHooks;
	readonly Action<Connection, string, Dictionary<string, string>?> notify;

	readonly Dictionary<string, DoorComponent> byId = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<string, WorldDoorState> stateById = new( StringComparer.OrdinalIgnoreCase );

	public DoorService(
		Scene scene,
		WorldStateService worldState,
		NexusLogger logger,
		AccountService accounts,
		ItemRegistry items,
		InventoryService inventory,
		PawnService pawns,
		Func<IEnumerable<IDoorHooks>> doorHooks,
		Action<Connection, string, Dictionary<string, string>?> notify )
	{
		this.scene = scene;
		this.worldState = worldState;
		this.logger = logger;
		this.accounts = accounts;
		this.items = items;
		this.inventory = inventory;
		this.pawns = pawns;
		this.doorHooks = doorHooks;
		this.notify = notify;
	}

	/// <summary>
	/// Bind every <see cref="DoorComponent"/> in the scene to its persisted <see cref="WorldDoorState"/>.
	/// </summary>
	public async Task Load()
	{
		var state = worldState.State;
		var stateDirty = false;

		foreach ( var door in scene.GetAll<DoorComponent>() )
		{
			if ( string.IsNullOrWhiteSpace( door.DoorId ) )
			{
				logger.Write( "content.invalid", $"DoorComponent on '{door.GameObject.Name}' has no DoorId, skipped" );
				continue;
			}

			if ( !byId.TryAdd( door.DoorId, door ) )
			{
				logger.Write( "content.invalid", $"Duplicate DoorId '{door.DoorId}' on '{door.GameObject.Name}', skipped" );
				continue;
			}

			var persisted = state.Doors.FirstOrDefault( d => string.Equals( d.DoorId, door.DoorId, StringComparison.OrdinalIgnoreCase ) );
			if ( persisted is null )
			{
				persisted = new WorldDoorState
				{
					DoorId = door.DoorId,
					AccessType = door.DefaultAccessType,
					AllowedFactions = new List<string>( door.DefaultAllowedFactions ),
					OverridePermissions = new List<string>( door.DefaultOverridePermissions ),
					KeyGroup = door.DefaultKeyGroup ?? "",
					Locked = door.DefaultLocked,
					Title = door.DisplayName ?? ""
				};
				state.Doors.Add( persisted );
				stateDirty = true;
			}

			stateById[door.DoorId] = persisted;
			ApplyToComponent( door, persisted );
		}

		if ( stateDirty )
			await worldState.SaveNow();
	}

	public WorldDoorState? GetState( string doorId ) => stateById.GetValueOrDefault( doorId );

	/// <summary>
	/// True if <paramref name="ctx"/> carries a physical key matching <paramref name="door"/>.
	/// </summary>
	public bool HasMatchingKey( PlayerContext ctx, DoorComponent door )
	{
		if ( !ctx.HasCharacter )
			return false;

		var state = GetState( door.DoorId );
		var keyGroup = state?.KeyGroup ?? door.DefaultKeyGroup;

		return inventory.FindFirstItem( ctx.Character!, item =>
		{
			var def = items.Get( item.Definition );
			if ( def is null || !string.Equals( def.Behavior, KeyBehavior.BehaviorName, StringComparison.OrdinalIgnoreCase ) )
				return false;

			return KeyMatchesDoor( item, door.DoorId, keyGroup );
		} ) is not null;
	}

	public static bool KeyMatchesDoor( ItemInstance keyItem, string doorId, string? keyGroup )
	{
		var itemDoorId = keyItem.GetData( KeyBehavior.DoorIdKey );
		if ( !string.IsNullOrEmpty( itemDoorId ) && string.Equals( itemDoorId, doorId, StringComparison.OrdinalIgnoreCase ) )
			return true;

		var itemGroup = keyItem.GetData( KeyBehavior.KeyGroupKey );
		if ( !string.IsNullOrEmpty( keyGroup ) && !string.IsNullOrEmpty( itemGroup )
			&& string.Equals( itemGroup, keyGroup, StringComparison.OrdinalIgnoreCase ) )
		{
			return true;
		}

		return false;
	}

	/// <summary>
	/// True if <paramref name="ctx"/> has authorized access to <paramref name="door"/> via override permission,
	/// physical key, faction rule or assignment.
	/// </summary>
	public bool HasAccess( PlayerContext ctx, DoorComponent door )
	{
		if ( !ctx.HasCharacter )
			return false;

		var state = GetState( door.DoorId );
		if ( state is null )
			return false;

		foreach ( var perm in state.OverridePermissions )
		{
			if ( !string.IsNullOrWhiteSpace( perm ) && ctx.Has( perm ) )
				return true;
		}

		if ( HasMatchingKey( ctx, door ) )
			return true;

		return state.AccessType switch
		{
			DoorAccessType.Faction => state.AllowedFactions.Any( f => string.Equals( f, ctx.Character!.Faction, StringComparison.OrdinalIgnoreCase ) ),
			DoorAccessType.Assigned => state.AssignedCharacterIds.Contains( ctx.Character!.Id ),
			_ => false
		};
	}

	/// <summary>
	/// True if <paramref name="ctx"/> is allowed to lock or unlock <paramref name="door"/>.
	/// </summary>
	public bool CanControlLock( PlayerContext ctx, DoorComponent door )
	{
		if ( !ctx.HasCharacter )
			return false;

		foreach ( var hook in doorHooks() )
		{
			var decision = hook.CanToggleLock( ctx, door );
			if ( decision.HasValue )
				return decision.Value;
		}

		return HasAccess( ctx, door ) || ctx.Has( "nexus.admin.doors" );
	}

	/// <summary>
	/// True if <paramref name="ctx"/> is allowed to open or close <paramref name="door"/> right now.
	/// </summary>
	public bool CanOpen( PlayerContext ctx, DoorComponent door )
	{
		if ( !ctx.HasCharacter )
			return false;

		foreach ( var hook in doorHooks() )
		{
			var decision = hook.CanOpenDoor( ctx, door );
			if ( decision.HasValue )
				return decision.Value;
		}

		if ( !door.IsLocked )
			return true;

		return HasAccess( ctx, door );
	}

	public string? TryToggleOpen( PlayerContext ctx, DoorComponent door )
	{
		if ( !IsInRange( ctx, door ) )
			return "err.interaction.too_far";

		if ( !CanOpen( ctx, door ) )
			return "err.door.locked";

		door.IsOpen = !door.IsOpen;
		return null;
	}

	public string? TryToggleLock( PlayerContext ctx, DoorComponent door )
	{
		if ( !IsInRange( ctx, door ) )
			return "err.interaction.too_far";

		if ( !CanControlLock( ctx, door ) )
			return "err.door.no_access";

		var state = GetState( door.DoorId );
		if ( state is null )
			return "err.generic";

		state.Locked = !state.Locked;
		door.IsLocked = state.Locked;
		if ( state.Locked )
			door.IsOpen = false;

		_ = worldState.SaveNow();
		logger.Write( state.Locked ? "door.lock" : "door.unlock",
			$"{ctx.Character!.Name} {(state.Locked ? "locked" : "unlocked")} door '{door.DoorId}'",
			ctx.Actor,
			payload: new Dictionary<string, object?> { ["doorId"] = door.DoorId, ["locked"] = state.Locked } );

		return state.Locked ? "ui.door.locked" : "ui.door.unlocked";
	}

	public string? TryKnock( PlayerContext ctx, DoorComponent door )
	{
		if ( !IsInRange( ctx, door ) )
			return "err.interaction.too_far";

		var doorPos = door.WorldPosition;
		foreach ( var session in accounts.Sessions )
		{
			if ( !session.Connection.IsActive )
				continue;

			var pawn = pawns.Get( session.Connection );
			if ( pawn is null || !pawn.IsValid() )
				continue;

			if ( Vector3.DistanceBetween( pawn.WorldPosition, doorPos ) <= KnockHearRange )
			{
				notify( session.Connection, "ui.door.knock_heard", new Dictionary<string, string>
				{
					["Door"] = door.GetDisplayTitle()
				} );
			}
		}

		return null;
	}

	/// <summary>
	/// Assign <paramref name="door"/> to <paramref name="target"/>, lock it and persist.
	/// </summary>
	public async Task<(bool Ok, string? MessageKey)> Assign( DoorComponent door, CharacterRecord target, LogActor actor )
	{
		var state = GetState( door.DoorId );
		if ( state is null )
			return (false, "err.generic");

		var previous = state.AssignedCharacterIds.Where( id => id != target.Id ).ToList();
		state.AccessType = DoorAccessType.Assigned;
		state.AssignedCharacterIds.Clear();
		state.AssignedCharacterIds.Add( target.Id );
		state.Locked = true;
		ApplyToComponent( door, state );
		door.IsOpen = false;

		await worldState.SaveNow();
		logger.Write( "door.assign", $"Assigned door '{door.DoorId}' to {target.Name}",
			actor,
			target: new LogActor { SteamId = target.OwnerSteamId, CharacterId = target.Id, Name = target.Name },
			payload: new Dictionary<string, object?> { ["doorId"] = door.DoorId } );

		foreach ( var hook in doorHooks() )
		{
			RunHook( () => hook.OnDoorAssigned( door, target, previous, actor ) );
		}

		return (true, null);
	}

	/// <summary>
	/// A failing schema hook must not undo or block a door change that is already saved.
	/// </summary>
	void RunHook( Action action )
	{
		try
		{
			action();
		}
		catch ( Exception e )
		{
			logger.Write( "door.hook_error", $"Door hook failed: {e.Message}" );
		}
	}

	/// <summary>
	/// Remove character assignment from <paramref name="door"/> and revert it to public unlocked.
	/// </summary>
	public async Task<bool> Unassign( DoorComponent door, LogActor actor )
	{
		var state = GetState( door.DoorId );
		if ( state is null )
			return false;

		var previous = state.AssignedCharacterIds.ToList();
		state.AssignedCharacterIds.Clear();
		state.AccessType = DoorAccessType.Public;
		state.Locked = false;
		ApplyToComponent( door, state );

		await worldState.SaveNow();
		logger.Write( "door.unassign", $"Unassigned door '{door.DoorId}'",
			actor,
			payload: new Dictionary<string, object?> { ["doorId"] = door.DoorId } );

		if ( previous.Count > 0 )
		{
			foreach ( var hook in doorHooks() )
			{
				RunHook( () => hook.OnDoorUnassigned( door, previous, actor ) );
			}
		}

		return true;
	}

	/// <summary>
	/// Set <paramref name="door"/> to faction-restricted (or back to public when <paramref name="factionId"/> is null).
	/// </summary>
	public async Task<bool> SetFaction( DoorComponent door, string? factionId, LogActor actor )
	{
		var state = GetState( door.DoorId );
		if ( state is null )
			return false;

		state.AllowedFactions.Clear();
		if ( string.IsNullOrEmpty( factionId ) )
		{
			state.AccessType = DoorAccessType.Public;
			state.Locked = false;
		}
		else
		{
			state.AccessType = DoorAccessType.Faction;
			state.AllowedFactions.Add( factionId );
			state.Locked = true;
			door.IsOpen = false;
		}

		ApplyToComponent( door, state );
		await worldState.SaveNow();
		logger.Write( "door.faction", $"Set door '{door.DoorId}' faction restriction to '{factionId ?? "none"}'",
			actor,
			payload: new Dictionary<string, object?> { ["doorId"] = door.DoorId, ["faction"] = factionId } );
		return true;
	}

	/// <summary>
	/// Create a physical key item bound to <paramref name="door"/> and insert it into <paramref name="target"/>'s inventory.
	/// </summary>
	public async Task<InventoryResult> IssueKey( DoorComponent door, CharacterRecord target, LogActor actor )
	{
		var keyDef = items.All.FirstOrDefault( d => string.Equals( d.Behavior, KeyBehavior.BehaviorName, StringComparison.OrdinalIgnoreCase ) );
		if ( keyDef is null )
			return InventoryResult.Fail( "err.door.no_key_item" );

		var state = GetState( door.DoorId );
		var data = new Dictionary<string, string>
		{
			[KeyBehavior.DoorIdKey] = door.DoorId,
			[KeyBehavior.LabelKey] = door.GetDisplayTitle()
		};
		if ( !string.IsNullOrEmpty( state?.KeyGroup ) )
			data[KeyBehavior.KeyGroupKey] = state.KeyGroup;

		var give = await inventory.GiveItem( target, keyDef.Id, 1, actor, data );
		if ( give.Ok )
		{
			logger.Write( "door.key_issued", $"Issued key for door '{door.DoorId}' to {target.Name}",
				actor,
				target: new LogActor { SteamId = target.OwnerSteamId, CharacterId = target.Id, Name = target.Name },
				payload: new Dictionary<string, object?> { ["doorId"] = door.DoorId, ["instance"] = give.Item?.Id } );
		}

		return give;
	}

	bool IsInRange( PlayerContext ctx, DoorComponent door )
	{
		var pawn = pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() || pawn.IsObserver )
			return false;

		var maxRange = door.InteractRange > 0f ? door.InteractRange : inventory.Settings.InteractRange;
		return Vector3.DistanceBetween( pawn.EyePosition, door.WorldPosition ) <= maxRange + 24f;
	}

	static void ApplyToComponent( DoorComponent door, WorldDoorState state )
	{
		door.IsLocked = state.Locked;
		door.SyncedTitle = !string.IsNullOrEmpty( state.Title ) ? state.Title : door.DisplayName;
	}
}
