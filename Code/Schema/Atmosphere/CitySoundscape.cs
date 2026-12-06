#nullable enable

using System;
using Nexus.HL2.Combine;
using Nexus.UI;

namespace Nexus.HL2.Atmosphere;

/// <summary>
/// Procedural Half-Life 2 ambient city soundscape synthesized via <see cref="SoundStream"/> (no external
/// audio files required). Produces a subtle low industrial Citadel drone + wind bed and periodic distant
/// city cues that escalate with the urban <see cref="AlertLevel"/>. Obeys <see cref="UiPreferences.AmbientVolume"/>.
/// </summary>
[Title( "City Soundscape" ), Category( "Nexus HL2" ), Icon( "graphic_eq" )]
public sealed class CitySoundscape : Component
{
	const int SampleRate = 22050;
	const float BedChunkSeconds = 4.0f;

	SoundStream? bedStream;
	SoundHandle? bedHandle;
	short[]? bedSamples;

	TimeSince sinceBedRefill;
	TimeSince sinceAccent;
	float nextAccentDelay = 24f;

	protected override void OnUpdate()
	{
		if ( Application.IsDedicatedServer )
			return;

		var volume = UiPreferences.Current?.AmbientVolume ?? 0.45f;
		if ( volume <= 0.01f )
		{
			StopBed();
			return;
		}

		MaintainAmbientBed( volume );
		MaintainDistantAccents( volume );
	}

	void MaintainAmbientBed( float volume )
	{
		try
		{
			if ( bedSamples is null )
				bedSamples = BuildIndustrialBed( (int)(SampleRate * BedChunkSeconds) );

			if ( bedStream is null || bedHandle is null || !bedHandle.IsPlaying )
			{
				bedStream = new SoundStream( SampleRate, 1 );
				bedStream.WriteData( bedSamples );
				bedHandle = bedStream.Play( volume * 0.26f, 1f );
				bedHandle.ListenLocal = true;
				sinceBedRefill = 0;
				return;
			}

			bedHandle.Volume = volume * 0.26f;

			// Keep the stream fed seamlessly before the current chunk drains.
			if ( sinceBedRefill >= BedChunkSeconds * 0.72f )
			{
				sinceBedRefill = 0;
				bedStream.WriteData( bedSamples );
			}
		}
		catch ( Exception )
		{
			StopBed();
		}
	}

	void MaintainDistantAccents( float volume )
	{
		if ( sinceAccent < nextAccentDelay )
			return;

		sinceAccent = 0;
		var alert = AlertClient.Current?.Level ?? AlertLevel.CivilStability;
		nextAccentDelay = alert >= AlertLevel.JudgmentWaiver ? 16f : 32f;

		if ( alert >= AlertLevel.JudgmentWaiver )
			PlayDistantSirenSwell( volume * 0.22f );
		else if ( alert == AlertLevel.Curfew )
			PlayDistantPatrolHum( volume * 0.18f );
	}

	void StopBed()
	{
		if ( bedHandle is not null && bedHandle.IsPlaying )
			bedHandle.Stop();
		bedHandle = null;
		bedStream = null;
	}

	protected override void OnDestroy()
	{
		StopBed();
	}

	/// <summary>
	/// Synthesizes a smooth, loopable low Citadel-style industrial drone + filtered wind murmur.
	/// </summary>
	static short[] BuildIndustrialBed( int sampleCount )
	{
		var pcm = new short[sampleCount];
		var rng = new Random( 4517 );
		var lp = 0f;
		var lp2 = 0f;

		for ( var i = 0; i < sampleCount; i++ )
		{
			var phase = i / (float)sampleCount;
			var twoPi = 2f * MathF.PI;
			// Integer-cycle frequencies ensure seamless looping with zero boundary click.
			var drone = MathF.Sin( twoPi * 196f * phase ) * 0.26f   // ~49 Hz sub hum
				+ MathF.Sin( twoPi * 294f * phase ) * 0.16f          // ~73.5 Hz fifth
				+ MathF.Sin( twoPi * 392f * phase ) * 0.08f;         // ~98 Hz octave

			var breath = 0.72f + 0.28f * MathF.Sin( twoPi * 1f * phase );

			// Double low-pass filtered noise creates soft cold urban wind.
			var white = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp += (white - lp) * 0.025f;
			lp2 += (lp - lp2) * 0.025f;

			// Short crossfade window at the loop edges guarantees click-free queueing.
			var edge = 1f;
			const int fadeSamples = 800;
			if ( i < fadeSamples )
				edge = i / (float)fadeSamples;
			else if ( i > sampleCount - fadeSamples )
				edge = (sampleCount - i) / (float)fadeSamples;

			var mixed = (drone * breath * 0.45f + lp2 * 1.4f) * edge;
			pcm[i] = (short)(Math.Clamp( mixed, -1f, 1f ) * short.MaxValue);
		}

		return pcm;
	}

	static void PlayDistantSirenSwell( float gain )
	{
		try
		{
			var count = (int)(SampleRate * 2.6f);
			var pcm = new short[count];
			var phase = 0f;

			for ( var i = 0; i < count; i++ )
			{
				var norm = i / (float)count;
				var env = MathF.Sin( norm * MathF.PI );
				// Slow haunting downward-upward distant Combine horn/siren sweep.
				var freq = 185f + MathF.Sin( norm * MathF.PI ) * 115f;
				phase += 2f * MathF.PI * freq / SampleRate;
				var wave = MathF.Sin( phase ) * 0.7f + MathF.Sin( phase * 2f ) * 0.2f;
				pcm[i] = (short)(Math.Clamp( wave * env * gain, -1f, 1f ) * short.MaxValue);
			}

			var stream = new SoundStream( SampleRate, 1 );
			stream.WriteData( pcm );
			var handle = stream.Play( 0.7f, 1f );
			handle.ListenLocal = true;
		}
		catch ( Exception )
		{
		}
	}

	static void PlayDistantPatrolHum( float gain )
	{
		try
		{
			var count = (int)(SampleRate * 1.8f);
			var pcm = new short[count];
			var phase = 0f;

			for ( var i = 0; i < count; i++ )
			{
				var norm = i / (float)count;
				var env = MathF.Sin( norm * MathF.PI );
				var freq = 140f - norm * 28f;
				phase += 2f * MathF.PI * freq / SampleRate;
				var wave = MathF.Sin( phase ) * 0.8f + MathF.Sin( phase * 1.5f ) * 0.2f;
				pcm[i] = (short)(Math.Clamp( wave * env * gain, -1f, 1f ) * short.MaxValue);
			}

			var stream = new SoundStream( SampleRate, 1 );
			stream.WriteData( pcm );
			var handle = stream.Play( 0.65f, 1f );
			handle.ListenLocal = true;
		}
		catch ( Exception )
		{
		}
	}
}
