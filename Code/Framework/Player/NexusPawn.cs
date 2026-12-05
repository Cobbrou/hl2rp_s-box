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

	/// <summary>
	/// Model path of the character being played. Public on purpose: everyone sees the body.
	/// </summary>
	[Sync( SyncFlags.FromHost ), Change( nameof( OnCharacterModelChanged ) )]
	public string CharacterModel { get; set; } = "";

	/// <summary>
	/// Physical description of the character. Public on purpose: anyone who looks at the body may read it.
	/// The name is <b>not</b> here: each client only receives the names it knows (<see cref="Characters.RecognitionNet"/>).
	/// </summary>
	[Sync( SyncFlags.FromHost )]
	public string CharacterDescription { get; set; } = "";

	/// <summary>
	/// Where the eyes are, on every machine (the host and other clients included).
	/// </summary>
	public Vector3 EyePosition => GetComponent<PlayerController>() is { } controller ? controller.EyePosition : WorldPosition + Vector3.Up * 64f;

	/// <summary>
	/// Where the eyes look, as last replicated to this machine.
	/// </summary>
	public Rotation EyeRotation => GetComponent<PlayerController>() is { } controller ? controller.EyeAngles.ToRotation() : WorldRotation;

	/// <summary>
	/// Horizontal look direction, as last replicated to this machine.
	/// </summary>
	public float FacingYaw => GetComponent<PlayerController>() is { } controller ? controller.EyeAngles.yaw : WorldRotation.Yaw();

	protected override void OnStart()
	{
		ApplyObserver();
		ApplyModel();
	}

	void OnCharacterModelChanged( string oldValue, string newValue )
	{
		ApplyModel();
	}

	void ApplyModel()
	{
		if ( string.IsNullOrEmpty( CharacterModel ) )
			return;

		var renderer = GetComponent<PlayerController>()?.Renderer;
		if ( renderer.IsValid() )
			renderer.Model = Model.Load( CharacterModel );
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
	[Rpc.Owner( NetFlags.HostOnly | NetFlags.Reliable )]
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
