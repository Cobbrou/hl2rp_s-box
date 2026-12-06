#nullable enable

using System;
using Nexus.Characters;
using Nexus.Player;

namespace Nexus.UI;

/// <summary>
/// Gently animates the scene camera while the local player is in the <see cref="CharacterMenu"/>,
/// giving the main menu a living Helix/Clockwork backdrop without touching any player pawn camera.
/// </summary>
[Title( "Menu Camera Controller" ), Category( "Nexus" ), Icon( "videocam" )]
public sealed class MenuCameraController : Component
{
	CameraComponent? trackedCamera;
	Vector3 anchorPosition;
	Angles anchorAngles;
	bool hasAnchor;
	float phase;

	protected override void OnUpdate()
	{
		if ( Application.IsDedicatedServer )
			return;

		var inMenu = CharacterClient.Current is null || CharacterClient.Current.InMenu;
		if ( !inMenu )
		{
			RestoreAnchor();
			return;
		}

		var cam = Scene.Camera;
		if ( cam is null || !cam.IsValid() )
			return;

		// Never touch a camera attached to a player pawn.
		if ( cam.GameObject.GetComponentInParent<NexusPawn>() is not null )
		{
			hasAnchor = false;
			trackedCamera = null;
			return;
		}

		if ( trackedCamera != cam || !hasAnchor )
		{
			trackedCamera = cam;
			anchorPosition = cam.WorldPosition;
			anchorAngles = cam.WorldRotation.Angles();
			hasAnchor = true;
		}

		phase += Time.Delta;
		var swayYaw = MathF.Sin( phase * 0.16f ) * 6.5f;
		var swayPitch = MathF.Sin( phase * 0.11f + 0.8f ) * 1.4f;
		var offset = cam.WorldRotation.Right * (MathF.Sin( phase * 0.14f ) * 18f)
			+ Vector3.Up * (MathF.Sin( phase * 0.19f ) * 5f);

		cam.WorldPosition = anchorPosition + offset;
		cam.WorldRotation = new Angles( anchorAngles.pitch + swayPitch, anchorAngles.yaw + swayYaw, anchorAngles.roll ).ToRotation();
	}

	void RestoreAnchor()
	{
		if ( hasAnchor && trackedCamera is not null && trackedCamera.IsValid() )
		{
			trackedCamera.WorldPosition = anchorPosition;
			trackedCamera.WorldRotation = anchorAngles.ToRotation();
		}

		hasAnchor = false;
		trackedCamera = null;
	}

	protected override void OnDestroy()
	{
		RestoreAnchor();
	}
}
