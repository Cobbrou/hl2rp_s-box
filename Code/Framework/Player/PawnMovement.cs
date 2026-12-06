#nullable enable

using System;
using Sandbox.Movement;
using Nexus.UI;

namespace Nexus.Player;

/// <summary>
/// Roleplay movement on top of the engine's <see cref="PlayerController"/> (docs/04-mecaniques.md §8): slow walking
/// speeds, a sprint and jumps paid with stamina, no bunny hopping or air strafing, the weapon lowered while sprinting,
/// and an optional head bob. Also applies the movement limits of an incapacitated pawn (restrained, escorted,
/// unconscious, dead). Runs on the owner, who simulates their own movement (ADR 0001 §4); the host only checks
/// the result (<see cref="MovementMonitor"/>, <see cref="FallDamageTracker"/>).
/// </summary>
[Title( "Pawn Movement" ), Category( "Nexus" ), Icon( "directions_walk" )]
public sealed class PawnMovement : Component, PlayerController.IEvents, ICameraModifier
{
	[Property, Group( "Speeds" )] public float WalkSpeed { get; set; } = 100f;
	[Property, Group( "Speeds" )] public float RunSpeed { get; set; } = 210f;

	/// <summary>
	/// Speed while holding the walk key (Alt): sneaking, following an escort, slow RP scenes.
	/// </summary>
	[Property, Group( "Speeds" )] public float SlowWalkSpeed { get; set; } = 60f;

	[Property, Group( "Speeds" )] public float JumpSpeed { get; set; } = 280f;

	/// <summary>
	/// Speed of a restrained player walking on their own.
	/// </summary>
	[Property, Group( "Speeds" )] public float RestrainedSpeed { get; set; } = 90f;

	[Property, Group( "Rules" )] public bool AllowBunnyHopping { get; set; }
	[Property, Group( "Rules" )] public bool AllowAirStrafing { get; set; }

	[Property, Group( "Stamina" )] public float StaminaMax { get; set; } = 100f;
	[Property, Group( "Stamina" )] public float SprintDrainPerSecond { get; set; } = 12f;
	[Property, Group( "Stamina" )] public float JumpCost { get; set; } = 15f;
	[Property, Group( "Stamina" )] public float RegenPerSecond { get; set; } = 14f;
	[Property, Group( "Stamina" )] public float RegenDelay { get; set; } = 1.2f;

	/// <summary>
	/// Strength of the head bob (0 = none). Players can also turn it off in the options.
	/// </summary>
	[Property, Group( "View" ), Range( 0f, 2f )] public float BobScale { get; set; } = 1f;

	public const string WalkAction = "Walk";

	const float EscortFollowDistance = 68f;
	const float EscortFollowSpeed = 135f;

	PlayerController? controller;
	NexusPawn? pawn;
	StaminaModel stamina = new();
	float bobTime;
	float bobWeight;
	float landDip;

	/// <summary>
	/// The local player's stamina, 0 to 1 (always 1 on other machines).
	/// </summary>
	public float StaminaFraction => IsProxy ? 1f : stamina.Fraction;

	/// <summary>
	/// True while the local player is out of breath and cannot sprint.
	/// </summary>
	public bool IsWinded => !IsProxy && stamina.IsWinded;

	public bool IsSprinting { get; private set; }

	protected override void OnStart()
	{
		controller = GetComponent<PlayerController>();
		pawn = GetComponent<NexusPawn>();
		stamina = new StaminaModel
		{
			Max = StaminaMax,
			SprintDrainPerSecond = SprintDrainPerSecond,
			JumpCost = JumpCost,
			RegenPerSecond = RegenPerSecond,
			RegenDelay = RegenDelay
		};

		if ( controller is not null )
			controller.EnableJumpBoost = AllowBunnyHopping;

		if ( GetComponent<MoveModeWalk>() is { } walk )
		{
			walk.EnableBunnyHopping = AllowBunnyHopping;
			walk.EnableAirStrafing = AllowAirStrafing;
		}
	}

	void PlayerController.IEvents.PreInput()
	{
		if ( IsProxy || controller is null || pawn is null )
			return;

		ApplyMovement( controller, pawn, Time.Delta );
	}

	void PlayerController.IEvents.OnJumped()
	{
		if ( !IsProxy )
			stamina.TryJump();
	}

	void PlayerController.IEvents.OnLanded( float distance, Vector3 impactVelocity )
	{
		if ( !IsProxy )
			landDip = MathF.Max( landDip, Math.Clamp( -impactVelocity.z / 700f, 0f, 1f ) * 4f );
	}

	void ApplyMovement( PlayerController controller, NexusPawn pawn, float seconds )
	{
		var weapon = GetComponent<PawnWeapon>();

		if ( pawn.IsObserver )
		{
			// The observer move mode has its own speeds.
			controller.UseInputControls = true;
			IsSprinting = false;
			stamina.Refill();
			SetWeaponLowered( weapon, false );
			return;
		}

		if ( pawn.IsUnconscious || pawn.IsDead )
		{
			controller.UseInputControls = false;
			controller.WishVelocity = Vector3.Zero;
			SetSpeeds( controller, 0f, 0f, 0f );
			Rest( seconds );
			SetWeaponLowered( weapon, false );
			return;
		}

		if ( pawn.IsRestrained )
		{
			SetSpeeds( controller, RestrainedSpeed, RestrainedSpeed, 0f );
			Rest( seconds );
			SetWeaponLowered( weapon, false );
			controller.UseInputControls = !FollowEscort( controller, pawn );
			return;
		}

		controller.UseInputControls = true;

		var slow = Input.Down( WalkAction );
		var runHeld = Input.Down( controller.AltMoveButton );
		if ( controller.RunByDefault )
			runHeld = !runHeld;

		var wantsSprint = runHeld && !slow && !controller.IsDucking;
		var moving = controller.WishVelocity.WithZ( 0f ).Length > 10f;
		IsSprinting = wantsSprint && moving && controller.IsOnGround && stamina.CanSprint;
		stamina.Tick( seconds, IsSprinting );

		var walk = slow ? SlowWalkSpeed : WalkSpeed;
		var run = wantsSprint && stamina.CanSprint ? RunSpeed : walk;
		SetSpeeds( controller, walk, run, stamina.CanJump ? JumpSpeed : 0f );

		// Sprinting with a raised weapon points it down, like any RP server (it stays raised for the host).
		SetWeaponLowered( weapon, IsSprinting );
	}

	/// <summary>
	/// Walk an escorted prisoner behind their escort. Returns false if there is no escort to follow.
	/// </summary>
	bool FollowEscort( PlayerController controller, NexusPawn pawn )
	{
		if ( pawn.EscortedBy == Guid.Empty )
			return false;

		var escorter = Scene.GetAll<NexusPawn>().FirstOrDefault( p => p.Network.OwnerId == pawn.EscortedBy );
		if ( escorter is null || !escorter.IsValid() )
			return false;

		var desired = escorter.WorldPosition - escorter.EyeRotation.Forward.WithZ( 0f ).Normal * EscortFollowDistance;
		var delta = (desired - WorldPosition).WithZ( 0f );
		var distance = delta.Length;
		controller.WishVelocity = distance > 16f
			? delta.Normal * MathF.Min( EscortFollowSpeed, distance * 3f )
			: Vector3.Zero;
		return true;
	}

	void Rest( float seconds )
	{
		IsSprinting = false;
		stamina.Tick( seconds, false );
	}

	static void SetSpeeds( PlayerController controller, float walk, float run, float jump )
	{
		controller.WalkSpeed = walk;
		controller.RunSpeed = run;
		controller.JumpSpeed = jump;
	}

	static void SetWeaponLowered( PawnWeapon? weapon, bool lowered )
	{
		if ( weapon is not null && weapon.LowerRequested != lowered )
			weapon.LowerRequested = lowered;
	}

	int ICameraModifier.CameraOrder => 10;

	void ICameraModifier.ModifyCamera( CameraComponent camera, ref CameraView view )
	{
		if ( IsProxy || Scene.Camera != camera || controller is null || controller.ThirdPerson )
			return;

		var seconds = Time.Delta;
		landDip = landDip.LerpTo( 0f, seconds * 7f );

		var enabled = BobScale > 0f && (UiPreferences.Current?.ViewBob ?? true) && pawn is { IsObserver: false, IsIncapacitated: false };
		var speed = controller.Velocity.WithZ( 0f ).Length;
		var target = enabled && controller.IsOnGround ? Math.Clamp( speed / MathF.Max( 1f, RunSpeed ), 0f, 1f ) : 0f;
		bobWeight = bobWeight.LerpTo( target, seconds * 8f );

		if ( !enabled )
			return;

		// One sine period per stride, two vertical dips (one per step); faster steps when running.
		bobTime += seconds * (2f + speed * 0.045f);
		var vertical = MathF.Sin( bobTime * 2f ) * 0.9f * bobWeight * BobScale;
		var lateral = MathF.Sin( bobTime ) * 0.6f * bobWeight * BobScale;

		view.Position += view.Rotation.Up * (vertical - landDip * BobScale) + view.Rotation.Right * lateral;
		view.Rotation *= new Angles( 0f, 0f, lateral * 0.7f ).ToRotation();
	}

	void ICameraModifier.PostCameraSetup( CameraComponent camera, in CameraView view )
	{
	}
}
