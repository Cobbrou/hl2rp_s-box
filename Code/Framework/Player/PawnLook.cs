#nullable enable

using System;

namespace Nexus.Player;

/// <summary>
/// Which pawn a player is looking at. Same rule on the host (to pick the target of an action) and on
/// clients (to show a name under the crosshair), so both agree. Stateless.
/// </summary>
public static class PawnLook
{
	/// <summary>
	/// Widest angle, in degrees, between the view direction and a pawn for it to count as looked at.
	/// Forgiving on purpose: aiming exactly at a moving player is tedious.
	/// </summary>
	public const float MaxAngle = 12f;

	/// <summary>
	/// The visible, non-observer pawn closest to the centre of <paramref name="viewer"/>'s view within
	/// <paramref name="maxDistance"/> world units, or null. Walls block the view.
	/// </summary>
	public static NexusPawn? Find( Scene scene, NexusPawn viewer, float maxDistance )
	{
		var eye = viewer.EyePosition;
		var forward = viewer.EyeRotation.Forward;
		var minDot = MathF.Cos( MaxAngle * MathF.PI / 180f );

		NexusPawn? best = null;
		var bestDot = minDot;

		foreach ( var pawn in scene.GetAll<NexusPawn>() )
		{
			if ( pawn == viewer || pawn.IsObserver || !pawn.IsValid() )
				continue;

			// Aim points from the knees to the eyes, so looking at the body or the face both work.
			foreach ( var point in AimPoints( pawn ) )
			{
				var offset = point - eye;
				var distance = offset.Length;
				if ( distance > maxDistance || distance < 1f )
					continue;

				var dot = offset.Normal.Dot( forward );
				if ( dot <= bestDot || !HasLineOfSight( scene, viewer, pawn, eye, point ) )
					continue;

				best = pawn;
				bestDot = dot;
			}
		}

		return best;
	}

	static IEnumerable<Vector3> AimPoints( NexusPawn pawn )
	{
		var feet = pawn.WorldPosition;
		var eyes = pawn.EyePosition;
		yield return eyes;
		yield return Vector3.Lerp( feet, eyes, 0.6f );
		yield return Vector3.Lerp( feet, eyes, 0.3f );
	}

	static bool HasLineOfSight( Scene scene, NexusPawn viewer, NexusPawn target, Vector3 from, Vector3 to )
	{
		var trace = scene.Trace.Ray( from, to )
			.IgnoreGameObjectHierarchy( viewer.GameObject )
			.IgnoreGameObjectHierarchy( target.GameObject )
			.Run();
		return !trace.Hit;
	}
}
