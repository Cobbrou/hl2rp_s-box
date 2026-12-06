#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Doors;
using Nexus.HL2.Chat;
using Nexus.HL2.Identity;
using Nexus.Interaction;
using Nexus.Items.Behaviors;
using Nexus.Player;

namespace Nexus.HL2.Combine;

/// <summary>
/// Scene system coordinating Combine Locks (<see cref="CombineLockComponent"/>) and Forcefields
/// (<see cref="ForcefieldComponent"/>) via <see cref="IDoorHooks"/> and <see cref="IInteractionHooks"/>
/// (docs/04-mecaniques.md §4.6).
/// </summary>
public sealed class CombineSecuritySystem : GameObjectSystem<CombineSecuritySystem>,
	IDoorHooks, IInteractionHooks, ICharacterHooks
{
	public const string ToggleLockdownOption = "hl2.lock.toggle_lockdown";
	public const string BreachLockOption = "hl2.lock.breach";
	public const string LockpickToolType = "lockpick";
	const string ForcefieldStatePrefix = "hl2.forcefield.";
	const float AccessSyncIntervalSeconds = 1.5f;

	readonly Dictionary<Guid, Vector3> lastSafePawnPos = new();
	bool initialized;
	bool clientComponentAdded;
	bool accessDirty;
	TimeSince sinceAccessSync;

	public CombineSecuritySystem( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 0, OnUpdate, "CombineSecuritySystem" );
	}

	void OnUpdate()
	{
		var server = Scene.Get<NexusServer>();
		if ( server is null )
			return;

		if ( !clientComponentAdded )
		{
			server.GameObject.GetOrAddComponent<ForcefieldClient>();
			clientComponentAdded = true;
		}

		if ( !Networking.IsHost || !server.IsReady )
			return;

		if ( !initialized )
		{
			initialized = true;
			LoadPersistedForcefields( server );
			accessDirty = true;
		}

		TickBreachedLocks();
		EnforceForcefieldBoundaries( server );

		if ( accessDirty || sinceAccessSync >= AccessSyncIntervalSeconds )
		{
			accessDirty = false;
			sinceAccessSync = 0;
			SyncForcefieldAccess( server );
		}
	}

	void LoadPersistedForcefields( NexusServer server )
	{
		if ( server.WorldState is null )
			return;

		foreach ( var ff in Scene.GetAll<ForcefieldComponent>() )
		{
			if ( string.IsNullOrWhiteSpace( ff.ForcefieldId ) )
				continue;

			var key = ForcefieldStatePrefix + ff.ForcefieldId;
			if ( server.WorldState.State.Data.TryGetValue( key, out var raw )
				&& Enum.TryParse<ForcefieldMode>( raw, ignoreCase: true, out var parsed ) )
			{
				ff.Mode = parsed;
			}
		}
	}

	void TickBreachedLocks()
	{
		var now = RealTime.Now;
		foreach ( var combineLock in Scene.GetAll<CombineLockComponent>() )
		{
			if ( combineLock.IsBreached && now >= combineLock.BreachedUntil )
			{
				combineLock.IsBreached = false;
				if ( combineLock.GetComponent<DoorComponent>() is { } door )
				{
					door.IsOpen = false;
					door.IsLocked = true;
				}
			}
		}
	}

	/// <summary>
	/// Host-authoritative anti-cheat fallback: pushes unauthorized pawns back if they somehow penetrate a forcefield.
	/// </summary>
	void EnforceForcefieldBoundaries( NexusServer server )
	{
		var fields = Scene.GetAll<ForcefieldComponent>().Where( f => f.IsValid() && f.Mode != ForcefieldMode.Disabled ).ToList();
		if ( fields.Count == 0 || server.Accounts is null )
			return;

		foreach ( var session in server.Accounts.Sessions )
		{
			var pawn = server.Pawns?.Get( session.Connection );
			if ( pawn is null || !pawn.IsValid() || pawn.IsObserver )
				continue;

			var ctx = server.Resolve( session.Connection );
			if ( ctx is null || !ctx.HasCharacter )
				continue;

			var pos = pawn.WorldPosition;
			var insideBlocked = false;

			foreach ( var ff in fields )
			{
				if ( CanPassForcefield( ctx, ff ) )
					continue;

				var local = ff.WorldTransform.PointToLocal( pos + Vector3.Up * 32f );
				var half = ff.BarrierSize * 0.5f;
				if ( MathF.Abs( local.x ) <= half.x + 8f
					&& MathF.Abs( local.y ) <= half.y
					&& MathF.Abs( local.z ) <= half.z )
				{
					insideBlocked = true;
					var safePos = lastSafePawnPos.TryGetValue( session.Connection.Id, out var prev )
						? prev
						: ff.WorldPosition + ff.WorldRotation.Forward * (half.x + 36f);
					// Through PawnService, so the movement checks know the host moved the pawn.
					server.Pawns?.Teleport( pawn, safePos, new Angles( 0f, pawn.FacingYaw, 0f ) );
					break;
				}
			}

			if ( !insideBlocked )
				lastSafePawnPos[session.Connection.Id] = pos;
		}
	}

	void SyncForcefieldAccess( NexusServer server )
	{
		if ( server.Accounts is null )
			return;

		var fields = Scene.GetAll<ForcefieldComponent>().Where( f => f.IsValid() && !string.IsNullOrWhiteSpace( f.ForcefieldId ) ).ToList();
		foreach ( var session in server.Accounts.Sessions )
		{
			if ( !session.Connection.IsActive )
				continue;

			var ctx = server.Resolve( session.Connection );
			var allowed = new List<string>();
			if ( ctx is not null && ctx.HasCharacter )
			{
				foreach ( var ff in fields )
				{
					if ( CanPassForcefield( ctx, ff ) )
						allowed.Add( ff.ForcefieldId );
				}
			}

			ForcefieldNet.SendAccess( session.Connection, allowed );
		}
	}

	public bool CanPassForcefield( PlayerContext ctx, ForcefieldComponent ff )
	{
		if ( ff.Mode == ForcefieldMode.Disabled )
			return true;

		if ( !ctx.HasCharacter || ctx.Character is null )
			return false;

		var pawn = ctx.Server.Pawns?.Get( ctx.Connection );
		if ( pawn is not null && pawn.IsValid() && pawn.IsObserver )
			return true;

		if ( ctx.Has( ForcefieldComponent.TogglePermission ) || ctx.Has( ForcefieldComponent.AdminPermission ) )
			return true;

		if ( ff.AllowedFactions.Any( f => string.Equals( f, ctx.Character.Faction, StringComparison.OrdinalIgnoreCase ) ) )
			return true;

		if ( ff.Mode == ForcefieldMode.AuthorizedOnly && ff.AllowValidCidInAuthorizedMode && ctx.Server.Inventory is not null )
		{
			// Citizens with a physical CID card who are NOT Anticitizens may pass in AuthorizedOnly mode.
			var cidItem = CidSystem.FindCarriedCid( ctx.Server.Inventory, ctx.Character );
			if ( cidItem is not null && CivilStatusEvaluator.Evaluate( ctx.Character ) != CivilStatus.Anticitizen )
				return true;
		}

		return false;
	}

	public async Task<string?> TrySetForcefieldMode( PlayerContext actor, ForcefieldComponent ff, ForcefieldMode mode )
	{
		if ( !actor.Has( ForcefieldComponent.TogglePermission ) && !actor.Has( ForcefieldComponent.AdminPermission ) )
			return "err.command.no_permission";

		ff.Mode = mode;
		accessDirty = true;

		if ( actor.Server.WorldState is { } worldState && !string.IsNullOrWhiteSpace( ff.ForcefieldId ) )
		{
			worldState.State.Data[ForcefieldStatePrefix + ff.ForcefieldId] = mode.ToString();
			await worldState.SaveNow();
		}

		actor.Server.Logger?.Write( "hl2.forcefield.mode",
			$"{actor.Character?.Name ?? actor.Connection.Name} set forcefield '{ff.ForcefieldId}' to {mode}",
			actor.Actor,
			payload: new Dictionary<string, object?> { ["forcefieldId"] = ff.ForcefieldId, ["mode"] = mode.ToString() } );

		return "hl2.forcefield.updated";
	}

	bool? IDoorHooks.CanOpenDoor( PlayerContext ctx, DoorComponent door )
	{
		var combineLock = door.GetComponent<CombineLockComponent>();
		if ( combineLock is null )
			return null;

		if ( combineLock.IsBreached )
			return true;

		if ( combineLock.IsLockdown )
			return combineLock.IsAuthorized( ctx );

		if ( !door.IsLocked )
			return true;

		return combineLock.IsAuthorized( ctx );
	}

	bool? IDoorHooks.CanToggleLock( PlayerContext ctx, DoorComponent door )
	{
		var combineLock = door.GetComponent<CombineLockComponent>();
		if ( combineLock is null )
			return null;

		return combineLock.IsAuthorized( ctx ) || ctx.Has( CombineLockComponent.UsePermission );
	}

	void IInteractionHooks.CollectInteractionOptions( PlayerContext ctx, GameObject target, List<InteractionOption> options )
	{
		if ( !ctx.HasCharacter )
			return;

		var combineLock = target.GetComponent<CombineLockComponent>();
		if ( combineLock is null )
			return;

		if ( ctx.Has( CombineLockComponent.ManagePermission ) || ctx.Has( CombineLockComponent.AdminPermission ) )
		{
			options.Add( new InteractionOption
			{
				Id = ToggleLockdownOption,
				LabelKey = combineLock.IsLockdown ? "hl2.lock.lockdown_off" : "hl2.lock.lockdown_on",
				Order = 40
			} );
		}

		if ( !combineLock.IsBreached && HasLockpick( ctx ) )
		{
			options.Add( new InteractionOption
			{
				Id = BreachLockOption,
				LabelKey = "hl2.lock.breach",
				ProgressLabelKey = "hl2.lock.breaching",
				DurationSeconds = MathF.Max( 2f, combineLock.BreachDurationSeconds ),
				Order = 50
			} );
		}
	}

	Task<(bool Handled, string? MessageKey)> IInteractionHooks.TryExecuteInteraction( PlayerContext ctx, GameObject target, string optionId )
	{
		var combineLock = target.GetComponent<CombineLockComponent>();
		if ( combineLock is null )
			return Task.FromResult<(bool, string?)>( (false, null) );

		if ( string.Equals( optionId, ToggleLockdownOption, StringComparison.OrdinalIgnoreCase ) )
		{
			if ( !ctx.Has( CombineLockComponent.ManagePermission ) && !ctx.Has( CombineLockComponent.AdminPermission ) )
				return Task.FromResult<(bool, string?)>( (true, "err.command.no_permission") );

			combineLock.IsLockdown = !combineLock.IsLockdown;
			combineLock.IsBreached = false;
			if ( combineLock.GetComponent<DoorComponent>() is { } door )
			{
				door.IsLocked = combineLock.IsLockdown;
				if ( combineLock.IsLockdown )
					door.IsOpen = false;
			}

			ctx.Server.Logger?.Write( "hl2.lock.lockdown",
				$"{ctx.Character?.Name ?? ctx.Connection.Name} set Combine lock lockdown={combineLock.IsLockdown} on '{target.Name}'",
				ctx.Actor );

			return Task.FromResult<(bool, string?)>( (true, combineLock.IsLockdown ? "hl2.lock.locked_down" : "hl2.lock.lockdown_lifted") );
		}

		if ( string.Equals( optionId, BreachLockOption, StringComparison.OrdinalIgnoreCase ) )
		{
			if ( !HasLockpick( ctx ) )
				return Task.FromResult<(bool, string?)>( (true, "err.hl2.need_lockpick") );

			combineLock.IsBreached = true;
			combineLock.BreachedUntil = RealTime.Now + CombineLockComponent.DefaultBreachResetSeconds;
			if ( combineLock.GetComponent<DoorComponent>() is { } door )
			{
				door.IsLocked = false;
				door.IsOpen = true;
			}

			var doorTitle = combineLock.GetComponent<DoorComponent>()?.GetDisplayTitle() ?? target.Name;
			ctx.Server.Logger?.Write( "hl2.lock.breached",
				$"{ctx.Character?.Name ?? ctx.Connection.Name} breached Combine lock on '{doorTitle}'",
				ctx.Actor,
				payload: new Dictionary<string, object?> { ["door"] = doorTitle } );

			// Alert all Civil Protection visors with tamper alarm & position!
			CombineHudSystem.Current?.PushAlert( "tamper", "hl2.visor.feed.tamper_title", "hl2.visor.feed.tamper_detail",
				new() { ["Door"] = doorTitle }, target.WorldPosition );

			if ( ctx.Server.Accounts is not null )
			{
				var cpConns = ctx.Server.Accounts.Sessions
					.Where( s => s.Connection.IsActive && ctx.Server.Resolve( s.Connection )?.Has( CombineHudSystem.HudPermission ) == true )
					.Select( s => s.Connection );
				CombineAudioNet.SendToMany( cpConns, CombineAudioNet.TamperAlarm );
			}

			return Task.FromResult<(bool, string?)>( (true, "hl2.lock.breached") );
		}

		return Task.FromResult<(bool, string?)>( (false, null) );
	}

	void ICharacterHooks.OnCharacterLoaded( AccountSession account, CharacterRecord character ) => accessDirty = true;
	void ICharacterHooks.OnCharacterFactionChanged( AccountSession account, CharacterRecord character, string previousFaction ) => accessDirty = true;
	void ICharacterHooks.OnCharacterUnloaded( AccountSession account, CharacterRecord character ) => lastSafePawnPos.Remove( account.Connection.Id );

	static bool HasLockpick( PlayerContext ctx )
	{
		if ( !ctx.HasCharacter || ctx.Server.Inventory is null || ctx.Server.Items is null )
			return false;

		var items = ctx.Server.Items;
		return ctx.Server.Inventory.FindFirstItem( ctx.Character!, instance =>
		{
			var def = items.Get( instance.Definition );
			return def is not null
				&& string.Equals( def.Behavior, ToolBehavior.BehaviorName, StringComparison.OrdinalIgnoreCase )
				&& string.Equals( def.GetParam( "toolType" ), LockpickToolType, StringComparison.OrdinalIgnoreCase );
		} ) is not null;
	}
}
