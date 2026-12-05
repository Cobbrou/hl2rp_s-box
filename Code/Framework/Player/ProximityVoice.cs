#nullable enable

namespace Nexus.Player;

/// <summary>
/// Proximity voice chat (docs/04-mecaniques.md §2.3), built on the engine's <see cref="Voice"/> component:
/// push-to-talk, played in 3D at the pawn, fading out with distance, and never sent beyond <see cref="Range"/>.
/// Goes on the player prefab next to <see cref="NexusPawn"/>.
/// <para>
/// ⚠️ Not host-authoritative (docs/05-architecture.md, "Voix"): the engine lets the <b>speaker's</b> machine pick
/// who its voice is sent to (<see cref="ExcludeFilter"/>), and each listener drops what comes from too far
/// (<see cref="ShouldHearVoice"/>). A modified client could still send its voice further.
/// </para>
/// </summary>
[Title( "Proximity Voice" ), Category( "Nexus" ), Icon( "record_voice_over" )]
public sealed class ProximityVoice : Voice
{
	/// <summary>
	/// Packets go a little beyond the range, where the falloff has made the voice almost silent anyway.
	/// </summary>
	const float CutoffFactor = 1.2f;

	/// <summary>
	/// How far the voice carries, in world units. Set by the host from <c>chat.voiceRange</c> in config.json.
	/// </summary>
	[Sync( SyncFlags.FromHost ), Change( nameof( OnRangeChanged ) )]
	public float Range { get; set; } = 600f;

	public ProximityVoice()
	{
		Mode = ActivateMode.PushToTalk;
		PushToTalkInput = "Voice";
		WorldspacePlayback = true;
	}

	protected override void OnStart()
	{
		// Lip-sync the character model.
		if ( !Renderer.IsValid() )
			Renderer = GetComponent<PlayerController>()?.Renderer;

		if ( Networking.IsHost && NexusServer.Current?.Config is { } config )
			Range = config.Chat.VoiceRange;

		ApplyRange();
	}

	void OnRangeChanged( float oldValue, float newValue ) => ApplyRange();

	void ApplyRange()
	{
		// The sound fades to nothing at the cutoff distance.
		Distance = Range * CutoffFactor;
	}

	float Cutoff => Range * CutoffFactor;

	/// <summary>
	/// On the speaker's machine: everyone whose pawn is out of range, or who has no pawn (character menu).
	/// A staff observer is heard by nobody, so they stay unnoticed.
	/// </summary>
	protected override IEnumerable<Connection> ExcludeFilter()
	{
		var speaker = GetComponent<NexusPawn>();
		var pawns = Scene.GetAll<NexusPawn>().ToList();

		foreach ( var connection in Connection.All )
		{
			if ( connection == Connection.Local )
				continue;

			if ( speaker is null || speaker.IsObserver )
			{
				yield return connection;
				continue;
			}

			var pawn = pawns.FirstOrDefault( p => p.Network.OwnerId == connection.Id );
			if ( pawn is null || pawn.WorldPosition.Distance( WorldPosition ) > Cutoff )
				yield return connection;
		}
	}

	/// <summary>
	/// On each listener's machine: drop voice from a speaker who is too far or observing, whatever their client sent.
	/// </summary>
	protected override bool ShouldHearVoice( Connection connection )
	{
		var speaker = GetComponent<NexusPawn>();
		if ( speaker is null || speaker.IsObserver )
			return false;

		// Our own voice, for the loopback option.
		if ( connection == Connection.Local )
			return true;

		var local = Connection.Local;
		var listener = Scene.GetAll<NexusPawn>().FirstOrDefault( p => p.Network.OwnerId == local.Id );
		return listener is not null && listener.WorldPosition.Distance( WorldPosition ) <= Cutoff;
	}
}
