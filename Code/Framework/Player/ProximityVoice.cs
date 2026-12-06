#nullable enable

using System;
using Sandbox.Audio;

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
	const string MaskMixerName = "NexusCombineMaskVoice";
	public const string CombineMaskFilter = "combine_mask";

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
		if ( GetComponent<NexusPawn>() is { } pawn )
			ApplyVoiceFilter( pawn.VoiceFilter );
	}

	/// <summary>
	/// Route voice playback through a filtered child mixer of <see cref="Mixer.Voice"/> (e.g. bandpass mask vocoder)
	/// or back to the default <see cref="Mixer.Voice"/> when empty. Verified on Engine 26.12.01.
	/// </summary>
	public void ApplyVoiceFilter( string? filter )
	{
		if ( Application.IsDedicatedServer )
			return;

		var voiceRoot = Mixer.Voice;
		if ( voiceRoot is null )
			return;

		if ( string.Equals( filter, CombineMaskFilter, StringComparison.OrdinalIgnoreCase ) )
		{
			var maskMixer = EnsureMaskMixer( voiceRoot );
			if ( maskMixer is not null )
			{
				VoiceMixer = maskMixer;
				return;
			}
		}

		VoiceMixer = voiceRoot;
	}

	static Mixer? EnsureMaskMixer( Mixer voiceRoot )
	{
		var existing = voiceRoot.GetChildren()?.FirstOrDefault( m => string.Equals( m.Name, MaskMixerName, StringComparison.Ordinal ) );
		if ( existing is not null )
			return existing;

		var created = voiceRoot.AddChild();
		if ( created is null )
			return null;

		created.Name = MaskMixerName;
		created.Spatializing = 1f;
		created.DistanceAttenuation = 1f;
		created.Occlusion = 1f;
		// Bandpass vocoder-like voice shaping (520 Hz - 2300 Hz) for gas-mask / Combine helmet comms.
		created.AddProcessor( new HighPassProcessor { Frequency = 520f, Resonance = 1.3f, Mix = 1f, Enabled = true } );
		created.AddProcessor( new LowPassProcessor { Frequency = 2300f, Resonance = 1.2f, Mix = 1f, Enabled = true } );
		return created;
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

			if ( speaker is null || speaker.IsObserver || speaker.IsUnconscious || speaker.IsDead )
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
		if ( speaker is null || speaker.IsObserver || speaker.IsUnconscious || speaker.IsDead )
			return false;

		// Our own voice, for the loopback option.
		if ( connection == Connection.Local )
			return true;

		var local = Connection.Local;
		var listener = Scene.GetAll<NexusPawn>().FirstOrDefault( p => p.Network.OwnerId == local.Id );
		return listener is not null && listener.WorldPosition.Distance( WorldPosition ) <= Cutoff;
	}
}
