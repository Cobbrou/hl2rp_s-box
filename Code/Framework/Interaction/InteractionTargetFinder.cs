#nullable enable

using Nexus.Player;

namespace Nexus.Interaction;

/// <summary>
/// Finds the <see cref="IInteractable"/> or <see cref="NexusPawn"/> a player is looking at.
/// Shared by host (validation) and client (crosshair hint) so both agree. Stateless.
/// </summary>
public static class InteractionTargetFinder
{
	public static GameObject? Find( Scene scene, NexusPawn viewer, float maxDistance )
	{
		var eye = viewer.EyePosition;
		var end = eye + viewer.EyeRotation.Forward * maxDistance;

		var trace = scene.Trace.Ray( eye, end )
			.IgnoreGameObjectHierarchy( viewer.GameObject )
			.Run();

		if ( trace.Hit && trace.GameObject.IsValid() )
		{
			var interactable = FindInteractableObject( trace.GameObject );
			if ( interactable is not null )
			{
				var pawn = interactable.GetComponent<NexusPawn>();
				if ( pawn is null || (!pawn.IsObserver && pawn != viewer) )
					return interactable;
			}
		}

		// Forgiving cone fallback for moving players.
		var lookedPawn = PawnLook.Find( scene, viewer, maxDistance );
		return lookedPawn?.GameObject;
	}

	public static GameObject? FindInteractableObject( GameObject obj )
	{
		var current = obj;
		while ( current.IsValid() )
		{
			if ( current.Components.Get<IInteractable>() is not null )
				return current;

			current = current.Parent;
		}

		return null;
	}
}
