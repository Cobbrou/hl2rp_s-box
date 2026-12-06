#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Characters;
using Nexus.Inventory;
using Nexus.Items;
using Nexus.Items.Behaviors;
using Nexus.Player;

namespace Nexus.HL2.Combine;

/// <summary>
/// Host-only domain service for physical restraints (handcuffs), inventory searching/confiscation,
/// escorting restrained targets and non-lethal knockouts (docs/04-mecaniques.md §4.5).
/// </summary>
public sealed class RestraintService
{
	public const float MaxActionRange = 140f;
	public const float MaxEscortDistance = 320f;
	public const float SearchConsentLifetimeSeconds = 25f;
	public const float StunWindowSeconds = 10f;
	public const float DefaultKnockoutDurationSeconds = 20f;
	public const string RestraintToolType = "restraint";

	sealed class StunTracker
	{
		public int Hits { get; set; }
		public float LastHitAt { get; set; }
	}

	sealed class ConsentRequest
	{
		public Guid SearcherConnectionId { get; init; }
		public float ExpiresAt { get; init; }
	}

	/// <summary>
	/// Active search sessions: searcher connection ID → target character ID &amp; target connection ID.
	/// </summary>
	readonly Dictionary<Guid, (Guid TargetConnectionId, Guid TargetInventoryId)> activeSearches = new();

	/// <summary>
	/// Pending voluntary search consent requests keyed by target connection ID.
	/// </summary>
	readonly Dictionary<Guid, ConsentRequest> pendingConsents = new();

	/// <summary>
	/// Granted voluntary search consents: (searcherConnId, targetConnId) → expiry time.
	/// </summary>
	readonly Dictionary<(Guid Searcher, Guid Target), float> grantedConsents = new();

	/// <summary>
	/// Active knockouts: victim connection ID → wake-up time.
	/// </summary>
	readonly Dictionary<Guid, float> unconsciousUntil = new();

	/// <summary>
	/// Recent non-lethal stun hits keyed by victim connection ID.
	/// </summary>
	readonly Dictionary<Guid, StunTracker> stunHits = new();

	/// <summary>
	/// True if <paramref name="ctx"/> carries a physical restraint tool (handcuffs/zip-ties).
	/// </summary>
	public bool HasRestraintTool( PlayerContext ctx )
	{
		if ( !ctx.HasCharacter || ctx.Server.Inventory is null || ctx.Server.Items is null )
			return false;

		var items = ctx.Server.Items;
		return ctx.Server.Inventory.FindFirstItem( ctx.Character!, instance =>
		{
			var def = items.Get( instance.Definition );
			return def is not null
				&& string.Equals( def.Behavior, ToolBehavior.BehaviorName, StringComparison.OrdinalIgnoreCase )
				&& string.Equals( def.GetParam( "toolType" ), RestraintToolType, StringComparison.OrdinalIgnoreCase );
		} ) is not null;
	}

	public string? TryRestrain( PlayerContext actor, NexusPawn targetPawn )
	{
		if ( !actor.HasCharacter || actor.Server.Pawns is null )
			return "err.command.no_character";

		var actorPawn = actor.Server.Pawns.Get( actor.Connection );
		if ( actorPawn is null || !actorPawn.IsValid() || actorPawn.IsIncapacitated || actorPawn.IsObserver )
			return "err.pawn.incapacitated";

		if ( targetPawn == actorPawn || targetPawn.IsObserver )
			return "err.command.self";

		if ( Vector3.DistanceBetween( actorPawn.WorldPosition, targetPawn.WorldPosition ) > MaxActionRange )
			return "err.interaction.too_far";

		if ( targetPawn.IsDead )
			return "err.death.target_dead";

		if ( targetPawn.IsRestrained )
			return "err.hl2.already_restrained";

		if ( !HasRestraintTool( actor ) )
			return "err.hl2.need_handcuffs";

		var targetConn = targetPawn.GameObject.Network.Owner;
		var targetCtx = targetConn is not null ? actor.Server.Resolve( targetConn ) : null;
		if ( targetCtx?.Character is null )
			return "err.command.target_no_character";

		targetPawn.IsRestrained = true;
		targetPawn.EscortedBy = Guid.Empty;
		actor.Server.Inventory?.ForceUnequipWeapon( targetCtx );
		actor.Server.Interaction?.Cancel( targetCtx.Connection );
		ReleaseAnyEscortLedBy( actor.Server, targetCtx.Connection.Id );

		actor.Server.Notify( targetCtx.Connection, "hl2.restraint.cuffed_you" );
		actor.Server.Logger?.Write( "hl2.restraint.cuff",
			$"{actor.Character!.Name} restrained {targetCtx.Character.Name}",
			actor.Actor, targetCtx.Actor );

		return "hl2.restraint.cuffed";
	}

	public string? TryUnrestrain( PlayerContext actor, NexusPawn targetPawn, bool adminOverride = false )
	{
		if ( !actor.HasCharacter || actor.Server.Pawns is null )
			return "err.command.no_character";

		var actorPawn = actor.Server.Pawns.Get( actor.Connection );
		if ( !adminOverride )
		{
			if ( actorPawn is null || !actorPawn.IsValid() || actorPawn.IsIncapacitated || actorPawn.IsObserver )
				return "err.pawn.incapacitated";

			if ( targetPawn == actorPawn )
				return "err.command.self";

			if ( Vector3.DistanceBetween( actorPawn.WorldPosition, targetPawn.WorldPosition ) > MaxActionRange )
				return "err.interaction.too_far";
		}

		if ( !targetPawn.IsRestrained )
			return "err.hl2.not_restrained";

		var targetConn = targetPawn.GameObject.Network.Owner;
		var targetCtx = targetConn is not null ? actor.Server.Resolve( targetConn ) : null;

		targetPawn.IsRestrained = false;
		targetPawn.EscortedBy = Guid.Empty;

		if ( targetCtx is not null )
		{
			actor.Server.Notify( targetCtx.Connection, "hl2.restraint.uncuffed_you" );
			actor.Server.Logger?.Write( "hl2.restraint.uncuff",
				$"{actor.Character!.Name} released {targetCtx.Character?.Name ?? targetCtx.Connection.Name}",
				actor.Actor, targetCtx.Actor );
		}

		return "hl2.restraint.uncuffed";
	}

	public async Task<string?> TryOpenSearch( PlayerContext searcher, NexusPawn targetPawn, float now )
	{
		if ( !searcher.HasCharacter || searcher.Server.Pawns is null || searcher.Server.Inventory is null )
			return "err.command.no_character";

		var searcherPawn = searcher.Server.Pawns.Get( searcher.Connection );
		if ( searcherPawn is null || !searcherPawn.IsValid() || searcherPawn.IsIncapacitated || searcherPawn.IsObserver )
			return "err.pawn.incapacitated";

		if ( targetPawn == searcherPawn || targetPawn.IsObserver )
			return "err.command.self";

		if ( Vector3.DistanceBetween( searcherPawn.WorldPosition, targetPawn.WorldPosition ) > MaxActionRange )
			return "err.interaction.too_far";

		var targetConn = targetPawn.GameObject.Network.Owner;
		var targetCtx = targetConn is not null ? searcher.Server.Resolve( targetConn ) : null;
		if ( targetCtx?.Character is null )
			return "err.command.target_no_character";

		// Voluntary search if the target is neither restrained, unconscious nor dead (a body can be searched freely).
		if ( !targetPawn.IsRestrained && !targetPawn.IsUnconscious && !targetPawn.IsDead )
		{
			var consentKey = (searcher.Connection.Id, targetCtx.Connection.Id);
			if ( !grantedConsents.TryGetValue( consentKey, out var validUntil ) || now > validUntil )
			{
				pendingConsents[targetCtx.Connection.Id] = new ConsentRequest
				{
					SearcherConnectionId = searcher.Connection.Id,
					ExpiresAt = now + SearchConsentLifetimeSeconds
				};

				var searcherLabel = searcher.Server.Recognition?.KnownName( targetCtx.Character, searcher.Character! )
					?? CharacterValidator.Excerpt( searcher.Character!.Description, 48 );
				searcher.Server.Notify( targetCtx.Connection, "hl2.search.consent_prompt", new Dictionary<string, string>
				{
					["Name"] = searcherLabel
				} );
				return "hl2.search.consent_sent";
			}
		}

		var targetInv = await searcher.Server.Inventory.EnsureCharacterInventory( targetCtx.Character );
		if ( !searcher.Server.Inventory.OpenSecondary( searcher, targetInv.Id, "hl2.search.title" ) )
			return "err.inventory.not_found";

		activeSearches[searcher.Connection.Id] = (targetCtx.Connection.Id, targetInv.Id);
		searcher.Server.Notify( targetCtx.Connection, "hl2.search.being_searched" );
		searcher.Server.Logger?.Write( "hl2.search.open",
			$"{searcher.Character!.Name} is searching {targetCtx.Character.Name}",
			searcher.Actor, targetCtx.Actor,
			new Dictionary<string, object?> { ["inventoryId"] = targetInv.Id, ["restrained"] = targetPawn.IsRestrained, ["unconscious"] = targetPawn.IsUnconscious, ["dead"] = targetPawn.IsDead } );

		return null;
	}

	public string? AcceptSearchConsent( PlayerContext target, float now )
	{
		if ( !pendingConsents.TryGetValue( target.Connection.Id, out var req ) || now > req.ExpiresAt )
		{
			pendingConsents.Remove( target.Connection.Id );
			return "err.hl2.no_search_request";
		}

		pendingConsents.Remove( target.Connection.Id );
		grantedConsents[(req.SearcherConnectionId, target.Connection.Id)] = now + SearchConsentLifetimeSeconds;

		var searcherSession = target.Server.Accounts?.Sessions.FirstOrDefault( s => s.Connection.Id == req.SearcherConnectionId );
		if ( searcherSession is not null && searcherSession.Connection.IsActive )
			target.Server.Notify( searcherSession.Connection, "hl2.search.consent_accepted" );

		return "hl2.search.consent_given";
	}

	/// <summary>
	/// Bound to <see cref="InventoryService.ValidateCharacterSearchAccess"/> so searching closes automatically
	/// if the searcher or target walks away, disconnects or loses restraint/consent.
	/// </summary>
	public string? ValidateSearchAccess( PlayerContext searcher, Guid inventoryId, float now )
	{
		if ( !activeSearches.TryGetValue( searcher.Connection.Id, out var entry ) || entry.TargetInventoryId != inventoryId )
			return "err.inventory.no_access";

		var searcherPawn = searcher.Server.Pawns?.Get( searcher.Connection );
		var targetPawn = searcher.Server.Pawns?.Get( entry.TargetConnectionId );
		if ( searcherPawn is null || !searcherPawn.IsValid() || searcherPawn.IsIncapacitated || searcherPawn.IsObserver )
		{
			activeSearches.Remove( searcher.Connection.Id );
			return "err.inventory.no_access";
		}

		if ( targetPawn is null || !targetPawn.IsValid() || targetPawn.IsObserver )
		{
			activeSearches.Remove( searcher.Connection.Id );
			return "err.inventory.no_access";
		}

		if ( Vector3.DistanceBetween( searcherPawn.WorldPosition, targetPawn.WorldPosition ) > MaxActionRange + 32f )
		{
			activeSearches.Remove( searcher.Connection.Id );
			return "err.interaction.too_far";
		}

		if ( !targetPawn.IsRestrained && !targetPawn.IsUnconscious && !targetPawn.IsDead )
		{
			var key = (searcher.Connection.Id, entry.TargetConnectionId);
			if ( !grantedConsents.TryGetValue( key, out var validUntil ) || now > validUntil )
			{
				activeSearches.Remove( searcher.Connection.Id );
				return "err.inventory.no_access";
			}
		}

		return null;
	}

	public string? TryToggleEscort( PlayerContext actor, NexusPawn targetPawn )
	{
		if ( !actor.HasCharacter || actor.Server.Pawns is null )
			return "err.command.no_character";

		var actorPawn = actor.Server.Pawns.Get( actor.Connection );
		if ( actorPawn is null || !actorPawn.IsValid() || actorPawn.IsIncapacitated || actorPawn.IsObserver )
			return "err.pawn.incapacitated";

		if ( targetPawn == actorPawn || targetPawn.IsObserver )
			return "err.command.self";

		if ( Vector3.DistanceBetween( actorPawn.WorldPosition, targetPawn.WorldPosition ) > MaxActionRange )
			return "err.interaction.too_far";

		if ( !targetPawn.IsRestrained || targetPawn.IsUnconscious )
			return "err.hl2.escort_requires_cuffed";

		var targetConn = targetPawn.GameObject.Network.Owner;
		var targetCtx = targetConn is not null ? actor.Server.Resolve( targetConn ) : null;

		if ( targetPawn.EscortedBy == actor.Connection.Id )
		{
			targetPawn.EscortedBy = Guid.Empty;
			if ( targetCtx is not null )
				actor.Server.Notify( targetCtx.Connection, "hl2.escort.released_you" );
			actor.Server.Logger?.Write( "hl2.escort.stop", $"{actor.Character!.Name} stopped escorting {targetCtx?.Character?.Name ?? "?"}", actor.Actor, targetCtx?.Actor );
			return "hl2.escort.stopped";
		}

		// One escorted prisoner per officer at a time.
		ReleaseAnyEscortLedBy( actor.Server, actor.Connection.Id );

		targetPawn.EscortedBy = actor.Connection.Id;
		if ( targetCtx is not null )
			actor.Server.Notify( targetCtx.Connection, "hl2.escort.started_you" );

		actor.Server.Logger?.Write( "hl2.escort.start", $"{actor.Character!.Name} started escorting {targetCtx?.Character?.Name ?? "?"}", actor.Actor, targetCtx?.Actor );
		return "hl2.escort.started";
	}

	/// <summary>
	/// Handle a non-lethal melee strike (e.g. stunstick). Returns true when handled non-lethally.
	/// </summary>
	public bool HandleNonLethalStrike( PlayerContext attacker, NexusPawn victimPawn, PlayerContext victim, ItemDefinition weapon, float now )
	{
		if ( !weapon.GetBoolParam( "nonLethal" ) )
			return false;

		var requiredHits = Math.Max( 1, weapon.GetIntParam( "knockoutHits", 3 ) );
		var stunDamage = MathF.Max( 1f, weapon.GetFloatParam( "damage", 10f ) );

		// Light non-lethal bruising down to 15 HP minimum.
		if ( victim.Character is not null && victim.Character.Health > 15f )
			victim.Character.Health = MathF.Max( 15f, victim.Character.Health - stunDamage * 0.4f );

		if ( !stunHits.TryGetValue( victim.Connection.Id, out var tracker ) || now - tracker.LastHitAt > StunWindowSeconds )
		{
			tracker = new StunTracker { Hits = 0, LastHitAt = now };
			stunHits[victim.Connection.Id] = tracker;
		}

		tracker.Hits++;
		tracker.LastHitAt = now;

		attacker.Server.Logger?.Write( "hl2.stun.hit",
			$"{attacker.Character!.Name} stunned {victim.Character!.Name} ({tracker.Hits}/{requiredHits})",
			attacker.Actor, victim.Actor,
			new Dictionary<string, object?> { ["weapon"] = weapon.Id, ["hits"] = tracker.Hits, ["required"] = requiredHits } );

		if ( tracker.Hits >= requiredHits )
		{
			stunHits.Remove( victim.Connection.Id );
			KnockOut( attacker, victimPawn, victim, DefaultKnockoutDurationSeconds, now );
		}
		else
		{
			attacker.Server.Notify( victim.Connection, "hl2.stun.struck" );
		}

		return true;
	}

	public void KnockOut( PlayerContext? attacker, NexusPawn victimPawn, PlayerContext victim, float durationSeconds, float now )
	{
		victimPawn.IsUnconscious = true;
		victimPawn.EscortedBy = Guid.Empty;
		unconsciousUntil[victim.Connection.Id] = now + MathF.Max( 3f, durationSeconds );

		victim.Server.Inventory?.ForceUnequipWeapon( victim );
		victim.Server.Interaction?.Cancel( victim.Connection );
		ReleaseAnyEscortLedBy( victim.Server, victim.Connection.Id );

		victim.Server.Notify( victim.Connection, "hl2.stun.knocked_out" );
		attacker?.Notify( "hl2.stun.target_down" );

		victim.Server.Logger?.Write( "hl2.stun.knockout",
			$"{victim.Character?.Name ?? victim.Connection.Name} knocked unconscious for {durationSeconds:0}s",
			attacker?.Actor, victim.Actor );

		foreach ( var hook in victim.Server.CombatHooks() )
			hook.OnCharacterDowned( attacker, victim, "unconscious" );
	}

	public string? TryWakeUp( PlayerContext actor, NexusPawn targetPawn, bool adminOverride = false )
	{
		if ( !adminOverride )
		{
			var actorPawn = actor.Server.Pawns?.Get( actor.Connection );
			if ( actorPawn is null || !actorPawn.IsValid() || actorPawn.IsIncapacitated || actorPawn.IsObserver )
				return "err.pawn.incapacitated";

			if ( Vector3.DistanceBetween( actorPawn.WorldPosition, targetPawn.WorldPosition ) > MaxActionRange )
				return "err.interaction.too_far";
		}

		if ( !targetPawn.IsUnconscious )
			return "err.hl2.not_unconscious";

		var targetConn = targetPawn.GameObject.Network.Owner;
		targetPawn.IsUnconscious = false;
		if ( targetConn is not null )
		{
			unconsciousUntil.Remove( targetConn.Id );
			actor.Server.Notify( targetConn, "hl2.stun.woken_up" );
		}

		return "hl2.stun.woke_target";
	}

	public void Tick( NexusServer server, float now )
	{
		// 1. Wake up unconscious players whose timer elapsed.
		foreach ( var (connId, wakeAt) in unconsciousUntil.ToList() )
		{
			if ( now < wakeAt )
				continue;

			unconsciousUntil.Remove( connId );
			var pawn = server.Pawns?.Get( connId );
			if ( pawn is not null && pawn.IsValid() && pawn.IsUnconscious )
			{
				pawn.IsUnconscious = false;
				var session = server.Accounts?.Sessions.FirstOrDefault( s => s.Connection.Id == connId );
				if ( session is not null && session.Connection.IsActive )
					server.Notify( session.Connection, "hl2.stun.woken_up" );
			}
		}

		// 2. Validate active escorts (release if escorter disappeared, is incapacitated or walked too far).
		if ( server.Pawns is not null )
		{
			foreach ( var pawn in server.Scene.GetAll<NexusPawn>() )
			{
				if ( pawn.EscortedBy == Guid.Empty )
					continue;

				var escorter = server.Pawns.Get( pawn.EscortedBy );
				if ( !pawn.IsRestrained || pawn.IsUnconscious
					|| escorter is null || !escorter.IsValid() || escorter.IsIncapacitated || escorter.IsObserver
					|| Vector3.DistanceBetween( pawn.WorldPosition, escorter.WorldPosition ) > MaxEscortDistance )
				{
					pawn.EscortedBy = Guid.Empty;
				}
			}
		}

		// 3. Expire stale search consents.
		foreach ( var (targetId, req) in pendingConsents.ToList() )
		{
			if ( now > req.ExpiresAt )
				pendingConsents.Remove( targetId );
		}

		foreach ( var (key, expires) in grantedConsents.ToList() )
		{
			if ( now > expires )
				grantedConsents.Remove( key );
		}
	}

	public void Forget( NexusServer server, Guid connectionId )
	{
		activeSearches.Remove( connectionId );
		pendingConsents.Remove( connectionId );
		unconsciousUntil.Remove( connectionId );
		stunHits.Remove( connectionId );
		ReleaseAnyEscortLedBy( server, connectionId );

		foreach ( var key in grantedConsents.Keys.Where( k => k.Searcher == connectionId || k.Target == connectionId ).ToList() )
			grantedConsents.Remove( key );
	}

	static void ReleaseAnyEscortLedBy( NexusServer server, Guid escorterConnectionId )
	{
		foreach ( var pawn in server.Scene.GetAll<NexusPawn>() )
		{
			if ( pawn.EscortedBy == escorterConnectionId )
				pawn.EscortedBy = Guid.Empty;
		}
	}
}
