namespace Nexus.Player;

/// <summary>
/// Network adapter of a player's body. Movement stays owned by the client (ADR 0001 §4); everything
/// else (observer state, teleports) is decided by the host.
/// </summary>
[Title( "Nexus Pawn" ), Category( "Nexus" ), Icon( "person" )]
public sealed class NexusPawn : Component
{
	public const string NoclipTag = "noclip";

	/// <summary>
	/// Staff observer mode: invisible to others, no collisions, free flight.
	/// 🔍 Still replicated to every client: a modified client could reveal observers. Network visibility (P2) would fix it.
	/// </summary>
	[Sync( SyncFlags.FromHost ), Change( nameof( OnObserverChanged ) )]
	public bool IsObserver { get; set; }

	protected override void OnStart()
	{
		ApplyObserver();
	}

	void OnObserverChanged( bool oldValue, bool newValue )
	{
		ApplyObserver();
	}

	void ApplyObserver()
	{
		// On every machine: nobody should bump into, or see, an observer.
		GameObject.Tags.Set( NoclipTag, IsObserver );

		foreach ( var renderer in GetComponentsInChildren<ModelRenderer>( true ) )
		{
			renderer.Enabled = !IsObserver || !IsProxy;
		}

		// Movement runs on the owner only.
		if ( !IsProxy && GetComponent<ObserverMoveMode>( true ) is { } observerMode )
		{
			observerMode.Enabled = IsObserver;
		}
	}

	/// <summary>
	/// Move the pawn. Runs on the owner, who simulates movement; only the host may call it.
	/// </summary>
	[Rpc.Owner( NetFlags.HostOnly )]
	public void TeleportTo( Vector3 position, Angles facing )
	{
		WorldPosition = position;
		Transform.ClearInterpolation();

		if ( GetComponent<PlayerController>() is { } controller )
		{
			controller.EyeAngles = facing;
			if ( controller.Body.IsValid() )
				controller.Body.Velocity = Vector3.Zero;
		}
	}
}
