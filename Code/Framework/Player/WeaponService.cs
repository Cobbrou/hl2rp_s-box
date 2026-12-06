#nullable enable

using System;
using Nexus.Inventory;
using Nexus.Items;
using Nexus.Items.Behaviors;

namespace Nexus.Player;

/// <summary>
/// Host-side weapon rules (docs/04-mecaniques.md §8): raising, fire rate, ammo, reloads, spread, hits and the
/// shove. Clients only predict the visuals; every outcome is decided here. Per-player timing lives in this
/// service (on <see cref="NexusServer"/>), never in static state.
/// </summary>
public sealed class WeaponService
{
	/// <summary>
	/// Two shots may arrive bunched by network jitter: allow one interval of burst, never a higher average rate.
	/// </summary>
	const float BurstIntervals = 1f;
	const float MeleeTraceRadius = 6f;
	const float ShoveUpSpeed = 110f;

	readonly Scene scene;
	readonly PawnService pawns;
	readonly InventoryService inventory;
	readonly ItemRegistry items;
	readonly DamageService damage;
	readonly NexusLogger logger;
	readonly Func<IEnumerable<ICombatHooks>> hooks;
	readonly Func<double> clock;
	readonly Random random = new();
	readonly Dictionary<Guid, WeaponState> states = new();

	sealed class WeaponState
	{
		public double NextFireAt;
		public double NextShoveAt;
		public double ReloadEndsAt;
		public Guid ReloadingInstance;
	}

	public WeaponService( Scene scene, PawnService pawns, InventoryService inventory, ItemRegistry items, DamageService damage,
		NexusLogger logger, Func<IEnumerable<ICombatHooks>> hooks, Func<double> clock )
	{
		this.scene = scene;
		this.pawns = pawns;
		this.inventory = inventory;
		this.items = items;
		this.damage = damage;
		this.logger = logger;
		this.hooks = hooks;
		this.clock = clock;
	}

	public void Forget( Guid connectionId ) => states.Remove( connectionId );

	/// <summary>
	/// Raise or lower the equipped weapon. Returns an error key to show the player, or null.
	/// </summary>
	public string? ToggleRaise( PlayerContext ctx )
	{
		var pawn = pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() || pawn.IsObserver )
			return null;

		if ( pawn.IsIncapacitated )
			return "err.pawn.incapacitated";

		var equipped = inventory.GetEquippedWeapon( ctx.Connection );
		if ( equipped is null )
			return "err.weapon.none_equipped";

		pawn.EquippedWeaponId = equipped.Value.Definition.Id;
		pawn.IsWeaponRaised = !pawn.IsWeaponRaised;
		return null;
	}

	/// <summary>
	/// Attack with the equipped, raised weapon: swing or shot, spread, ammo, damage. Returns an error key or null.
	/// Too-fast requests are dropped silently (the client already paces itself; only a cheat gets here).
	/// </summary>
	public string? Fire( PlayerContext ctx )
	{
		var pawn = pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() || pawn.IsObserver || pawn.IsIncapacitated || !pawn.IsWeaponRaised )
			return null;

		var equipped = inventory.GetEquippedWeapon( ctx.Connection );
		if ( equipped is null )
		{
			pawn.EquippedWeaponId = "";
			pawn.IsWeaponRaised = false;
			return null;
		}

		var (instance, definition) = equipped.Value;
		var stats = WeaponStats.From( definition );
		var state = GetState( ctx.Connection.Id );
		var now = clock();

		if ( IsReloading( state, instance.Id, now ) )
			return null;

		if ( now < state.NextFireAt - stats.FireInterval * BurstIntervals )
			return null;

		state.NextFireAt = Math.Max( state.NextFireAt, now ) + stats.FireInterval;

		if ( !inventory.TryConsumeEquippedAmmo( ctx.Connection, out _ ) )
			return "err.weapon.no_ammo";

		var start = pawn.EyePosition;
		var direction = ApplySpread( pawn.EyeRotation, stats.Spread );
		var end = start + direction * stats.Range;

		var trace = scene.Trace.Ray( start, end )
			.IgnoreGameObjectHierarchy( pawn.GameObject )
			.WithoutTags( NexusPawn.NoclipTag );
		if ( stats.IsMelee )
			trace = trace.Radius( MeleeTraceRadius );
		var result = trace.Run();

		var victimPawn = result.Hit && result.GameObject.IsValid() ? result.GameObject.GetComponentInParent<NexusPawn>() : null;
		if ( victimPawn == pawn )
			victimPawn = null;

		pawn.GetComponent<PawnWeapon>()?.ShowAttack( result.Hit ? result.EndPosition : end, result.Normal, result.Hit, victimPawn is not null );

		if ( victimPawn is null || victimPawn.IsObserver || victimPawn.IsDead )
			return null;

		var victimConnection = victimPawn.GameObject.Network.Owner;
		var victim = victimConnection is not null ? ctx.Server.Resolve( victimConnection ) : null;
		if ( victim?.Character is null )
			return null;

		foreach ( var hook in hooks() )
		{
			if ( hook.OnWeaponAttack( ctx, victimPawn, victim, definition, instance ) )
				return null;
		}

		damage.Apply( victim, stats.Damage, ctx, $"weapon:{definition.Id}", new Dictionary<string, object?>
		{
			["weapon"] = definition.Id,
			["distance"] = MathF.Round( Vector3.DistanceBetween( start, result.EndPosition ) )
		} );

		return null;
	}

	/// <summary>
	/// Reload the equipped weapon from a matching ammo item of the primary inventory (the same rules as its
	/// <c>reload</c> action, so it is logged as <c>item.consume</c>), then keep it from firing for its reload time.
	/// </summary>
	public string? Reload( PlayerContext ctx )
	{
		var pawn = pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() || pawn.IsObserver )
			return null;

		if ( pawn.IsIncapacitated )
			return "err.pawn.incapacitated";

		var equipped = inventory.GetEquippedWeapon( ctx.Connection );
		if ( equipped is null )
			return "err.weapon.none_equipped";

		var (instance, definition) = equipped.Value;
		var stats = WeaponStats.From( definition );
		var state = GetState( ctx.Connection.Id );
		var now = clock();

		if ( stats.IsMelee || IsReloading( state, instance.Id, now ) )
			return null;

		var before = instance.GetInt( WeaponBehavior.AmmoKey );
		if ( before >= stats.ClipSize )
			return null;

		var primaryId = inventory.GetPrimaryId( ctx.Connection );
		var primary = primaryId is { } id ? inventory.GetLoaded( id ) : null;
		var ammo = primary?.Items.FirstOrDefault( item => IsMatchingAmmo( item, stats.AmmoType ) );
		if ( primary is null || ammo is null )
			return "err.weapon.no_reserve";

		var result = inventory.TryExecuteAction( ctx, primary.Id, ammo.Id, AmmoBehavior.ReloadAction );
		if ( !result.Ok )
			return result.MessageKey ?? "err.generic";

		state.ReloadingInstance = instance.Id;
		state.ReloadEndsAt = now + stats.ReloadSeconds;
		state.NextFireAt = Math.Max( state.NextFireAt, state.ReloadEndsAt );

		pawn.GetComponent<PawnWeapon>()?.ShowReload( stats.ReloadSeconds, before <= 0 );
		return null;
	}

	/// <summary>
	/// Push the player in front away without hurting them (stunstick secondary attack, docs/04-mecaniques.md §8).
	/// </summary>
	public string? Shove( PlayerContext ctx )
	{
		var pawn = pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() || pawn.IsObserver || pawn.IsIncapacitated || !pawn.IsWeaponRaised )
			return null;

		var equipped = inventory.GetEquippedWeapon( ctx.Connection );
		if ( equipped is null )
			return null;

		var stats = WeaponStats.From( equipped.Value.Definition );
		var state = GetState( ctx.Connection.Id );
		var now = clock();
		if ( !stats.CanShove || now < state.NextShoveAt )
			return null;

		state.NextShoveAt = now + stats.ShoveInterval;

		var target = PawnLook.Find( scene, pawn, stats.Range + 16f );
		var weapon = pawn.GetComponent<PawnWeapon>();
		if ( target is null || target.IsDead || target.IsUnconscious )
		{
			weapon?.ShowShove( false );
			return null;
		}

		var direction = (target.WorldPosition - pawn.WorldPosition).WithZ( 0f ).Normal;
		if ( direction.IsNearZeroLength )
			direction = pawn.EyeRotation.Forward.WithZ( 0f ).Normal;

		target.ApplyPush( direction * stats.ShoveForce + Vector3.Up * ShoveUpSpeed );
		weapon?.ShowShove( true );

		var targetConnection = target.GameObject.Network.Owner;
		var targetCtx = targetConnection is not null ? ctx.Server.Resolve( targetConnection ) : null;
		logger.Write( "combat.shove",
			$"{ctx.Character?.Name ?? ctx.Connection.Name} shoved {targetCtx?.Character?.Name ?? targetConnection?.Name ?? "?"}",
			ctx.Actor,
			target: targetCtx?.Actor,
			payload: new Dictionary<string, object?> { ["weapon"] = equipped.Value.Definition.Id } );

		return null;
	}

	bool IsMatchingAmmo( ItemInstance item, string ammoType )
	{
		var definition = items.Get( item.Definition );
		return definition is not null
			&& string.Equals( definition.Behavior, AmmoBehavior.BehaviorName, StringComparison.OrdinalIgnoreCase )
			&& string.Equals( definition.GetParam( "ammoType" ), ammoType, StringComparison.OrdinalIgnoreCase );
	}

	static bool IsReloading( WeaponState state, Guid instanceId, double now )
	{
		return state.ReloadingInstance == instanceId && now < state.ReloadEndsAt;
	}

	/// <summary>
	/// A direction inside a cone of <paramref name="spreadDegrees"/> around the view, evenly spread over its disc.
	/// </summary>
	Vector3 ApplySpread( Rotation eyes, float spreadDegrees )
	{
		if ( spreadDegrees <= 0f )
			return eyes.Forward;

		var radius = MathF.Tan( spreadDegrees * MathF.PI / 180f ) * MathF.Sqrt( (float)random.NextDouble() );
		var angle = (float)random.NextDouble() * MathF.PI * 2f;
		return (eyes.Forward + eyes.Right * (MathF.Cos( angle ) * radius) + eyes.Up * (MathF.Sin( angle ) * radius)).Normal;
	}

	WeaponState GetState( Guid connectionId )
	{
		if ( !states.TryGetValue( connectionId, out var state ) )
		{
			state = new WeaponState();
			states[connectionId] = state;
		}

		return state;
	}
}
