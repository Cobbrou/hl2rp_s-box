#nullable enable

using System;

namespace Nexus.HL2.Combine;

/// <summary>
/// Client-side synthesized Combine audio cues via <see cref="SoundStream"/> (verified on Engine 26.12.01).
/// Provides immediate radio clicks, dispatch chimes, alert tones and biosignal flatlines without requiring
/// external sound assets yet. Always no-op on dedicated servers.
/// </summary>
public static class CombineAudio
{
	const int SampleRate = 22050;

	public static void PlayRadioClick( bool closing = false )
	{
		PlayTones( closing
			? new[] { (1320f, 0.045f, 0.16f), (940f, 0.055f, 0.14f) }
			: new[] { (980f, 0.04f, 0.16f), (1460f, 0.05f, 0.15f) } );
	}

	public static void PlayDispatchChime()
	{
		PlayTones( new[]
		{
			(587.3f, 0.16f, 0.22f),
			(440.0f, 0.18f, 0.22f),
			(659.3f, 0.24f, 0.20f)
		} );
	}

	public static void PlayAlertTone( AlertLevel level )
	{
		if ( level == AlertLevel.CivilStability )
		{
			PlayTones( new[] { (523.2f, 0.12f, 0.18f), (659.3f, 0.18f, 0.18f) } );
			return;
		}

		var high = level >= AlertLevel.JudgmentWaiver ? 880f : 740f;
		var low = level >= AlertLevel.JudgmentWaiver ? 520f : 560f;
		PlayTones( new[]
		{
			(high, 0.20f, 0.24f),
			(low, 0.20f, 0.24f),
			(high, 0.22f, 0.24f)
		} );
	}

	public static void PlayBiosignalLoss()
	{
		PlayTones( new[]
		{
			(1040f, 0.11f, 0.24f),
			(0f, 0.06f, 0f),
			(1040f, 0.11f, 0.24f),
			(0f, 0.06f, 0f),
			(980f, 0.52f, 0.22f)
		} );
	}

	public static void PlayTerminalBeep( bool error = false )
	{
		PlayTones( error
			? new[] { (260f, 0.12f, 0.20f), (210f, 0.15f, 0.18f) }
			: new[] { (1120f, 0.05f, 0.14f) } );
	}

	public static void PlayTamperAlarm()
	{
		PlayTones( new[]
		{
			(920f, 0.10f, 0.22f),
			(640f, 0.10f, 0.22f),
			(920f, 0.10f, 0.22f)
		} );
	}

	static void PlayTones( (float Freq, float Duration, float Gain)[] segments )
	{
		if ( Application.IsDedicatedServer )
			return;

		try
		{
			var totalSamples = 0;
			foreach ( var (_, dur, _) in segments )
				totalSamples += Math.Max( 1, (int)(dur * SampleRate) );

			var pcm = new short[totalSamples];
			var cursor = 0;
			foreach ( var (freq, dur, gain) in segments )
			{
				var count = Math.Max( 1, (int)(dur * SampleRate) );
				var fade = Math.Min( 120, count / 4 );

				for ( var i = 0; i < count && cursor < totalSamples; i++, cursor++ )
				{
					if ( freq <= 0f || gain <= 0f )
					{
						pcm[cursor] = 0;
						continue;
					}

					var env = 1f;
					if ( i < fade )
						env = i / (float)fade;
					else if ( i > count - fade )
						env = (count - i) / (float)fade;

					var t = i / (float)SampleRate;
					// Slight square/harmonic blend gives the cold Combine synth timbre.
					var wave = MathF.Sin( 2f * MathF.PI * freq * t ) * 0.78f
						+ MathF.Sin( 4f * MathF.PI * freq * t ) * 0.15f
						+ MathF.Sin( 6f * MathF.PI * freq * t ) * 0.07f;
					var sample = Math.Clamp( wave * gain * env, -1f, 1f );
					pcm[cursor] = (short)(sample * short.MaxValue);
				}
			}

			var stream = new SoundStream( SampleRate, 1 );
			stream.WriteData( pcm );
			var handle = stream.Play( 0.65f, 1f );
			handle.ListenLocal = true;
		}
		catch ( Exception )
		{
			// Never interrupt gameplay if audio output is unavailable (headless test / muted device).
		}
	}
}
