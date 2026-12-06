#nullable enable

using System;

namespace Nexus.Player;

/// <summary>
/// Detects hard landings from the positions the host sees, in pure C#. The host cannot use the controller's own
/// ground state (<c>IsOnGround</c> and <c>Velocity</c> are not computed on proxies), so it derives the vertical speed
/// from successive positions, remembers the fastest descent and reports it when the fall stops abruptly.
/// Teleports (implausible speeds) and host placements (<see cref="Exempt"/>) never count as falls.
/// </summary>
public sealed class FallDamageTracker
{
	/// <summary>
	/// A fall ends when the downward speed drops below this share of the fastest descent in one sample.
	/// </summary>
	const float LandingSpeedShare = 0.4f;

	/// <summary>
	/// Downward speed under which the player is not falling at all (walking down stairs or a slope).
	/// </summary>
	const float MinFallSpeed = 120f;

	/// <summary>
	/// Samples further apart than this (a host hitch) restart the track instead of guessing.
	/// </summary>
	const double MaxSampleGap = 0.5;

	/// <summary>
	/// Seconds the descent must stay stopped to count as a landing.
	/// </summary>
	const float LandingConfirmSeconds = 0.1f;

	readonly Func<FallDamageSettings> settings;
	readonly Func<double> clock;
	readonly Dictionary<Guid, Track> tracks = new();

	sealed class Track
	{
		public Vector3 Position;
		public double At;
		public float PeakFallSpeed;
		public float StoppedFor;
		public double ExemptUntil;
	}

	public FallDamageTracker( Func<FallDamageSettings> settings, Func<double> clock )
	{
		this.settings = settings;
		this.clock = clock;
	}

	/// <summary>
	/// The host just placed this player (spawn, teleport): ignore their movement for a while.
	/// </summary>
	public void Exempt( Guid playerId )
	{
		var track = Get( playerId );
		track.ExemptUntil = clock() + settings().GraceSeconds;
		track.PeakFallSpeed = 0f;
		track.StoppedFor = 0f;
	}

	public void Forget( Guid playerId ) => tracks.Remove( playerId );

	/// <summary>
	/// Damage <paramref name="impactSpeed"/> deals under <paramref name="config"/> (0 below the safe speed).
	/// </summary>
	public static float DamageFor( float impactSpeed, FallDamageSettings config )
	{
		if ( impactSpeed <= config.SafeSpeed )
			return 0f;

		var range = MathF.Max( 1f, config.FatalSpeed - config.SafeSpeed );
		return MathF.Min( 1f, (impactSpeed - config.SafeSpeed) / range ) * config.FatalDamage;
	}

	/// <summary>
	/// Feed the player's current position. Returns the downward impact speed (u/s) when a fall just ended above the
	/// safe speed, otherwise null.
	/// </summary>
	public float? Sample( Guid playerId, Vector3 position, bool exempt )
	{
		var config = settings();
		var now = clock();

		if ( !tracks.TryGetValue( playerId, out var track ) )
		{
			tracks[playerId] = new Track { Position = position, At = now };
			return null;
		}

		var seconds = now - track.At;
		if ( seconds <= 0.0001 )
			return null;

		var previous = track.Position;
		track.Position = position;
		track.At = now;

		if ( !config.Enabled || exempt || now < track.ExemptUntil || seconds > MaxSampleGap )
		{
			track.PeakFallSpeed = 0f;
			track.StoppedFor = 0f;
			return null;
		}

		var velocity = (position - previous) / (float)seconds;
		if ( velocity.Length > config.TeleportSpeed )
		{
			track.PeakFallSpeed = 0f;
			track.StoppedFor = 0f;
			return null;
		}

		var fallSpeed = -velocity.z;
		if ( fallSpeed >= MinFallSpeed && fallSpeed > track.PeakFallSpeed * LandingSpeedShare )
		{
			track.PeakFallSpeed = MathF.Max( track.PeakFallSpeed, fallSpeed );
			track.StoppedFor = 0f;
			return null;
		}

		if ( track.PeakFallSpeed <= 0f )
			return null;

		// Replicated positions can repeat for a frame between two network updates: the descent must stay stopped
		// for a moment before it counts as a landing.
		track.StoppedFor += (float)seconds;
		if ( track.StoppedFor < LandingConfirmSeconds )
			return null;

		var impact = track.PeakFallSpeed;
		track.PeakFallSpeed = 0f;
		track.StoppedFor = 0f;
		return impact > config.SafeSpeed ? impact : null;
	}

	Track Get( Guid playerId )
	{
		if ( !tracks.TryGetValue( playerId, out var track ) )
		{
			track = new Track { Position = Vector3.Zero, At = double.MinValue };
			tracks[playerId] = track;
		}

		return track;
	}
}
