using System;
using Sandbox.Movement;

namespace Nexus.Player;

/// <summary>
/// Free flight without gravity, used by staff in observer mode. Disabled by default; <see cref="NexusPawn"/>
/// enables it on the owner. Collisions are removed by the <c>noclip</c> tag (see ProjectSettings/Collision.config).
/// Adapted from the engine's sandbox NoclipMoveMode.
/// </summary>
[Title( "Observer Move Mode" ), Category( "Nexus" ), Icon( "visibility_off" )]
public sealed class ObserverMoveMode : MoveMode
{
	[Property] public float Speed { get; set; } = 600;
	[Property] public float SlowSpeed { get; set; } = 200;
	[Property] public float FastMultiplier { get; set; } = 2;

	public override int Score( PlayerController controller ) => 1000;

	protected override void OnUpdateAnimatorState( SkinnedModelRenderer renderer )
	{
		renderer.Animation.Parameters.TrySet( "b_noclip", true );
		renderer.Animation.Parameters.TrySet( "duck", 0f );
	}

	public override void UpdateRigidBody( Rigidbody body )
	{
		body.Gravity = false;
		body.LinearDamping = 0f;
		body.AngularDamping = 1f;
	}

	public override void AddVelocity()
	{
		var body = Controller.Body;
		var target = Controller.WishVelocity;
		const float responseTime = 0.075f;
		var fraction = 1f - MathF.Exp( -Time.Delta / responseTime );
		var velocity = Vector3.Lerp( body.Velocity, target, fraction );

		body.Velocity = (velocity - target).IsNearlyZero( 0.01f ) ? target : velocity;
	}

	public override void OnModeBegin()
	{
		Controller.IsClimbing = true;
		Controller.Body.Gravity = false;
	}

	public override void OnModeEnd( MoveMode next )
	{
		Controller.IsClimbing = false;
	}

	public override Vector3 UpdateMove( Rotation eyes, Vector3 input )
	{
		var direction = eyes * input.ClampLength( 1 );
		if ( direction.IsNearlyZero( 0.1f ) )
			direction = 0;

		if ( Input.Down( "jump" ) )
			direction += Vector3.Up;

		var speed = Speed;
		if ( Input.Down( Controller.AltMoveButton ) )
			speed *= FastMultiplier;
		if ( Input.Down( "duck" ) )
			speed = SlowSpeed;

		return direction * speed;
	}
}
