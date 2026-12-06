#nullable enable

using System;

namespace Nexus.Player;

/// <summary>
/// Compares successive replicated positions of each pawn (ADR 0001 §4). Pure logic, host only: the caller feeds
/// samples and decides what to do with a <see cref="MovementViolation"/> (log, staff alert). Never corrects movement.
/// </summary>
public sealed class MovementMonitor
{
	readonly Func<MovementSettings> settings;
	readonly Func<double> clock;
	readonly Dictionary<Guid, Track> tracks = new();

	/// <param name="clock">Current time in seconds, monotonic (e.g. <c>RealTime.Now</c>).</param>
	public MovementMonitor( Func<MovementSettings> settings, Func<double> clock )
	{
		this.settings = settings;
		this.clock = clock;
	}

	/// <summary>
	/// The host moved this player itself (teleport, spawn): forget the last position and ignore it for a while.
	/// </summary>
	public void Exempt( Guid connectionId )
	{
		var track = GetTrack( connectionId );
		track.HasSample = false;
		track.ExemptUntil = clock() + Math.Max( 0f, settings().GraceSeconds );
	}

	/// <summary>
	/// Record <paramref name="position"/> for <paramref name="connectionId"/>. <paramref name="exempt"/> is true while the
	/// player legitimately moves in unusual ways (observer, escorted, dead). Returns a violation to report, or null.
	/// </summary>
	public MovementViolation? Sample( Guid connectionId, Vector3 position, bool exempt )
	{
		var rules = settings();
		var now = clock();
		var track = GetTrack( connectionId );

		if ( !rules.Enabled || exempt || now < track.ExemptUntil || !track.HasSample )
		{
			Remember( track, position, now );
			return null;
		}

		var seconds = (float)(now - track.Time);
		if ( seconds < 0.05f )
			return null;

		var from = track.Position;
		Remember( track, position, now );

		var delta = position - from;
		var horizontal = delta.WithZ( 0 ).Length;
		var horizontalSpeed = horizontal / seconds;
		var riseSpeed = delta.z / seconds;

		string? kind = null;
		var speed = horizontalSpeed;
		if ( horizontal > rules.TeleportDistance )
			kind = "teleport";
		else if ( horizontalSpeed > rules.MaxHorizontalSpeed )
			kind = "speed";
		else if ( riseSpeed > rules.MaxRiseSpeed )
		{
			kind = "rise";
			speed = riseSpeed;
		}

		if ( kind is null )
			return null;

		if ( now < track.NextAlertAt )
		{
			track.Suppressed++;
			return null;
		}

		var violation = new MovementViolation( kind, from, position, seconds, speed, track.Suppressed );
		track.Suppressed = 0;
		track.NextAlertAt = now + Math.Max( 0f, rules.AlertCooldownSeconds );
		return violation;
	}

	public void Forget( Guid connectionId ) => tracks.Remove( connectionId );

	Track GetTrack( Guid connectionId )
	{
		if ( !tracks.TryGetValue( connectionId, out var track ) )
		{
			track = new Track();
			tracks[connectionId] = track;
		}

		return track;
	}

	static void Remember( Track track, Vector3 position, double now )
	{
		track.Position = position;
		track.Time = now;
		track.HasSample = true;
	}

	sealed class Track
	{
		public Vector3 Position;
		public double Time;
		public bool HasSample;
		public double ExemptUntil;
		public double NextAlertAt;
		public int Suppressed;
	}
}
