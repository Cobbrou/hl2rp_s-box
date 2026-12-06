#nullable enable

using System;

namespace Nexus.Player;

/// <summary>
/// Network adapter for weapon raising/lowering and host-validated firing (docs/04-mecaniques.md §8).
/// </summary>
public static class WeaponNet
{
	const float MaxFireRange = 4000f;
	const float DefaultMeleeRange = 90f;
	const float DefaultDamage = 20f;

	[Rpc.Host]
	public static void RequestToggleRaise()
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.Pawns is null || ctx.Server.Inventory is null )
			return;

		if ( !ctx.RateLimit( "weapon.raise", 4, 1f ) )
			return;

		var pawn = ctx.Server.Pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() || pawn.IsObserver )
			return;

		if ( pawn.IsIncapacitated )
		{
			ctx.Notify( "err.pawn.incapacitated" );
			return;
		}

		var equipped = ctx.Server.Inventory.GetEquippedWeapon( ctx.Connection );
		if ( equipped is null )
		{
			ctx.Notify( "err.weapon.none_equipped" );
			return;
		}

		pawn.EquippedWeaponId = equipped.Value.Definition.Id;
		pawn.IsWeaponRaised = !pawn.IsWeaponRaised;
	}

	[Rpc.Host]
	public static void RequestFire()
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.Pawns is null || ctx.Server.Inventory is null )
			return;

		if ( !ctx.RateLimit( "weapon.fire", 5, 1f ) )
			return;

		var pawn = ctx.Server.Pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() || pawn.IsObserver || pawn.IsIncapacitated )
			return;

		if ( !pawn.IsWeaponRaised )
			return;

		var equipped = ctx.Server.Inventory.GetEquippedWeapon( ctx.Connection );
		if ( equipped is null )
		{
			pawn.EquippedWeaponId = "";
			pawn.IsWeaponRaised = false;
			return;
		}

		if ( !ctx.Server.Inventory.TryConsumeEquippedAmmo( ctx.Connection, out _ ) )
		{
			ctx.Notify( "err.weapon.no_ammo" );
			return;
		}

		pawn.PlayAttackAnimation();

		var def = equipped.Value.Definition;
		var isMelee = def.GetIntParam( "clipSize" ) <= 0;
		var range = isMelee ? DefaultMeleeRange : MaxFireRange;
		var damage = MathF.Max( 1f, def.GetFloatParam( "damage", DefaultDamage ) );

		var start = pawn.EyePosition;
		var end = start + pawn.EyeRotation.Forward * range;
		var trace = ctx.Server.Scene.Trace.Ray( start, end )
			.IgnoreGameObjectHierarchy( pawn.GameObject )
			.Run();

		if ( !trace.Hit || !trace.GameObject.IsValid() )
			return;

		var victimPawn = trace.GameObject.GetComponentInParent<NexusPawn>();
		if ( victimPawn is null || victimPawn == pawn || victimPawn.IsObserver || victimPawn.IsDead )
			return;

		var victimConn = victimPawn.GameObject.Network.Owner;
		var victimCtx = victimConn is not null ? ctx.Server.Resolve( victimConn ) : null;
		if ( victimCtx?.Character is null )
			return;

		foreach ( var hook in ctx.Server.CombatHooks() )
		{
			if ( hook.OnWeaponAttack( ctx, victimPawn, victimCtx, def, equipped.Value.Instance ) )
				return;
		}

		victimCtx.Character.Health = MathF.Max( 0f, victimCtx.Character.Health - damage );
		Characters.CharacterNet.SendHealth( victimCtx.Connection, victimCtx.Character.Health );
		ctx.Server.Logger?.Write( "combat.damage",
			$"{ctx.Character!.Name} hit {victimCtx.Character.Name} with {def.Id} for {damage:0} dmg (hp: {victimCtx.Character.Health:0})",
			ctx.Actor,
			target: victimCtx.Actor,
			payload: new Dictionary<string, object?>
			{
				["weapon"] = def.Id,
				["damage"] = damage,
				["remainingHealth"] = victimCtx.Character.Health
			} );

		foreach ( var hook in ctx.Server.CombatHooks() )
		{
			hook.OnCharacterDamaged( ctx, victimCtx, damage, victimCtx.Character.Health );
		}

		// Death raises OnCharacterDowned( "lethal" ) and OnCharacterDied for every hook.
		if ( victimCtx.Character.Health <= 0f )
			ctx.Server.Deaths?.Kill( victimCtx, ctx, $"weapon:{def.Id}" );
	}
}
