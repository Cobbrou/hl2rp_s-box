#nullable enable

using System;
using Nexus.Characters;
using Nexus.Inventory;
using Nexus.Items;
using Nexus.Items.Behaviors;

namespace Nexus.Player;

/// <summary>
/// Death and respawn cycle (docs/04-mecaniques.md §1.3). Host only. A character at 0 health dies: the pawn
/// is marked dead, the configured items drop on the body (open question Q5), and the player waits
/// <see cref="DeathSettings.RespawnSeconds"/> before respawning at a spawn point with the NLR reminder.
/// Logs <c>combat.death</c>, <c>combat.respawn</c> and <c>item.death_drop</c>.
/// </summary>
public sealed class DeathService
{
	sealed class DeathState
	{
		public Guid CharacterId { get; init; }
		public float DiedAt { get; init; }
	}

	readonly NexusLogger logger;
	readonly DeathSettings settings;
	readonly PawnService pawns;
	readonly InventoryService inventory;
	readonly WorldItemService worldItems;
	readonly ItemRegistry items;
	readonly Func<IEnumerable<ICombatHooks>> hooks;
	readonly Func<PlayerContext, Transform> findSpawn;
	readonly Func<float> now;

	/// <summary>
	/// Dead players, by connection ID.
	/// </summary>
	readonly Dictionary<Guid, DeathState> dead = new();

	public DeathService( NexusLogger logger, DeathSettings settings, PawnService pawns, InventoryService inventory,
		WorldItemService worldItems, ItemRegistry items, Func<IEnumerable<ICombatHooks>> hooks,
		Func<PlayerContext, Transform> findSpawn, Func<float> now )
	{
		this.logger = logger;
		this.settings = settings;
		this.pawns = pawns;
		this.inventory = inventory;
		this.worldItems = worldItems;
		this.items = items;
		this.hooks = hooks;
		this.findSpawn = findSpawn;
		this.now = now;
	}

	public DeathSettings Settings => settings;

	float RespawnDelay => Math.Max( 0, settings.RespawnSeconds );

	/// <summary>
	/// Seconds after death of the automatic respawn, or 0 if disabled.
	/// </summary>
	float AutoRespawnDelay => settings.AutoRespawnSeconds <= 0 ? 0f : Math.Max( settings.AutoRespawnSeconds, RespawnDelay );

	float RespawnHealth => Math.Clamp( settings.RespawnHealth, 1f, 100f );

	public bool IsDead( Connection connection ) => dead.ContainsKey( connection.Id );

	/// <summary>
	/// Kill <paramref name="victim"/>'s character. Returns an error key (already dead, no pawn…) or null.
	/// <paramref name="cause"/> is a short code stored in the log (<c>weapon:hl2.pistol</c>, <c>admin</c>).
	/// </summary>
	public string? Kill( PlayerContext victim, PlayerContext? attacker, string cause )
	{
		var character = victim.Character;
		if ( character is null )
			return "err.command.target_no_character";

		var pawn = pawns.Get( victim.Connection );
		if ( pawn is null || !pawn.IsValid() )
			return "err.command.target_no_pawn";

		if ( pawn.IsObserver )
			return "err.death.observer";

		if ( pawn.IsDead || dead.ContainsKey( victim.Connection.Id ) )
			return "err.death.already_dead";

		character.Health = 0f;
		CharacterNet.SendHealth( victim.Connection, 0f );

		victim.Server.Interaction?.Cancel( victim.Connection );
		victim.Server.VendorService?.Close( victim.Connection );
		inventory.CloseSecondary( victim.Connection );

		var position = pawn.WorldPosition;
		var dropped = DropItems( victim, position );

		pawn.IsWeaponRaised = false;
		pawn.EquippedWeaponId = "";
		pawn.IsUnconscious = false;
		pawn.IsRestrained = false;
		pawn.EscortedBy = Guid.Empty;
		pawn.IsDead = true;
		ReleaseEscortsLedBy( victim.Connection.Id );

		dead[victim.Connection.Id] = new DeathState { CharacterId = character.Id, DiedAt = now() };

		logger.Write( "combat.death",
			$"{character.Name} died ({cause}){(attacker?.Character is { } killer ? $", killed by {killer.Name}" : "")}",
			attacker?.Actor,
			victim.Actor,
			new Dictionary<string, object?>
			{
				["cause"] = cause,
				["x"] = position.x,
				["y"] = position.y,
				["z"] = position.z,
				["droppedItems"] = dropped
			} );

		DeathNet.SendDeath( victim.Connection, RespawnDelay, AutoRespawnDelay );

		foreach ( var hook in hooks() )
		{
			try
			{
				hook.OnCharacterDowned( attacker, victim, "lethal" );
				hook.OnCharacterDied( attacker, victim, cause );
			}
			catch ( Exception e )
			{
				logger.Write( "hook.error", $"{hook.GetType().Name}.OnCharacterDied failed: {e.Message}" );
			}
		}

		return null;
	}

	/// <summary>
	/// The dead player asked to respawn. Error key while the delay is not over, else null.
	/// </summary>
	public string? TryRespawn( PlayerContext ctx )
	{
		if ( !dead.TryGetValue( ctx.Connection.Id, out var state ) )
			return "err.death.not_dead";

		if ( now() - state.DiedAt < RespawnDelay )
			return "err.death.too_early";

		Respawn( ctx, inPlace: false, issuer: null );
		return null;
	}

	/// <summary>
	/// Staff revive: back on their feet where they lie, health restored. Returns an error key or null.
	/// </summary>
	public string? Revive( PlayerContext target, LogActor issuer )
	{
		if ( !dead.ContainsKey( target.Connection.Id ) )
			return "err.death.target_not_dead";

		Respawn( target, inPlace: true, issuer );
		return null;
	}

	void Respawn( PlayerContext ctx, bool inPlace, LogActor? issuer )
	{
		dead.Remove( ctx.Connection.Id );

		var character = ctx.Character;
		if ( character is not null )
		{
			character.Health = RespawnHealth;
			CharacterNet.SendHealth( ctx.Connection, character.Health );
		}

		var pawn = pawns.Get( ctx.Connection );
		if ( pawn is not null && pawn.IsValid() )
		{
			pawn.IsDead = false;
			pawn.IsRestrained = false;
			pawn.IsUnconscious = false;
			pawn.EscortedBy = Guid.Empty;

			if ( !inPlace )
			{
				var spawn = findSpawn( ctx );
				pawns.Teleport( pawn, spawn.Position, spawn.Rotation.Angles() );
			}
		}

		logger.Write( "combat.respawn",
			$"{character?.Name ?? ctx.Connection.Name} {(inPlace ? "revived in place" : "respawned")}",
			issuer ?? ctx.Actor,
			issuer is null ? null : ctx.Actor,
			new Dictionary<string, object?> { ["inPlace"] = inPlace } );

		DeathNet.SendAlive( ctx.Connection );
		ctx.Notify( inPlace ? "ui.death.revived" : "ui.death.respawned" );

		foreach ( var hook in hooks() )
		{
			try
			{
				hook.OnCharacterRespawned( ctx, inPlace );
			}
			catch ( Exception e )
			{
				logger.Write( "hook.error", $"{hook.GetType().Name}.OnCharacterRespawned failed: {e.Message}" );
			}
		}
	}

	/// <summary>
	/// Respawn the players whose automatic delay is over, forget those who left. Call a few times per second.
	/// </summary>
	public void Tick( Func<Guid, PlayerContext?> resolveByConnectionId )
	{
		if ( dead.Count == 0 )
			return;

		var autoDelay = AutoRespawnDelay;
		var time = now();
		foreach ( var (connectionId, state) in dead.ToList() )
		{
			var ctx = resolveByConnectionId( connectionId );
			if ( ctx?.Character is null || ctx.Character.Id != state.CharacterId )
			{
				dead.Remove( connectionId );
				continue;
			}

			if ( autoDelay > 0f && time - state.DiedAt >= autoDelay )
				Respawn( ctx, inPlace: false, issuer: null );
		}
	}

	/// <summary>
	/// The character stops being played (menu, disconnect). A dead one comes back alive at a spawn point next
	/// time: the timer is not kept across sessions. Call before the character is saved.
	/// </summary>
	public void OnCharacterUnloaded( Connection connection, CharacterRecord character )
	{
		var wasDead = dead.Remove( connection.Id );
		if ( !wasDead && character.Health > 0f )
			return;

		character.Health = RespawnHealth;
		character.Position = null;
	}

	/// <summary>
	/// Move the selected items from the victim's inventory to the ground around the body. Returns how many.
	/// </summary>
	int DropItems( PlayerContext victim, Vector3 at )
	{
		inventory.ForceUnequipWeapon( victim );

		var taken = inventory.TakeForDeathDrop( victim, ( definition, instance ) => ShouldDrop( victim, definition, instance ) );
		for ( var i = 0; i < taken.Count; i++ )
		{
			var instance = taken[i];

			// Spread the items in a small ring so they don't stack inside each other.
			var angle = taken.Count <= 1 ? 0f : MathF.PI * 2f * i / taken.Count;
			var offset = new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), 0f ) * (taken.Count <= 1 ? 0f : 18f);
			var position = at + offset + Vector3.Up * 12f;
			worldItems.Spawn( instance, position, Rotation.FromYaw( Game.Random.Float( 0f, 360f ) ), persistent: false );

			logger.Write( "item.death_drop",
				$"{victim.Character?.Name ?? victim.Connection.Name} dropped {instance.Quantity}x {instance.Definition} on death",
				victim.Actor,
				payload: new Dictionary<string, object?>
				{
					["item"] = instance.Definition,
					["instance"] = instance.Id,
					["quantity"] = instance.Quantity,
					["x"] = position.x,
					["y"] = position.y,
					["z"] = position.z
				} );
		}

		return taken.Count;
	}

	bool ShouldDrop( PlayerContext victim, ItemDefinition? definition, ItemInstance instance )
	{
		if ( definition is null )
			return false;

		foreach ( var hook in hooks() )
		{
			var answer = hook.ShouldDropOnDeath( victim, definition, instance );
			if ( answer is not null )
				return answer.Value;
		}

		if ( definition.HasFlag( DeathSettings.KeepFlag ) )
			return false;

		if ( settings.DropAll || definition.HasFlag( DeathSettings.DropFlag ) )
			return true;

		if ( settings.DropWeapons && string.Equals( definition.Behavior, WeaponBehavior.BehaviorName, StringComparison.OrdinalIgnoreCase ) )
			return true;

		return settings.DropFlags.Any( definition.HasFlag );
	}

	void ReleaseEscortsLedBy( Guid escorterConnectionId )
	{
		foreach ( var other in pawns.All )
		{
			if ( other.EscortedBy == escorterConnectionId )
				other.EscortedBy = Guid.Empty;
		}
	}
}
