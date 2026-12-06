#nullable enable

using System;
using Nexus.Characters;
using Nexus.HL2.Combine;
using Nexus.Player;

namespace Nexus.HL2.UI;

/// <summary>
/// Diegetic Civil Protection visor HUD (docs/07-ui-ux.md §1 &amp; §2):
/// optical cyan helmet vignette, subtle scanlines, Overwatch boot sequence on spawn, unit designation,
/// local biosignal telemetry, urban alert level, active unit roster, live tactical feed and 3D-projected
/// world waypoints for recent alerts (/request, biosignal loss, lock tamper).
/// Displayed only when the host pushes an enabled <see cref="CombineHudSnapshot"/>.
/// </summary>
[Title( "Combine Visor HUD" ), Category( "Nexus HL2" ), Icon( "visibility" )]
public sealed partial class CombineVisorHud
{
	public sealed class ProjectedWaypoint
	{
		public string Kind { get; set; } = "info";
		public string Tag { get; set; } = "";
		public string DistanceLabel { get; set; } = "";
		public float ScreenX { get; set; }
		public float ScreenY { get; set; }
	}

	const float BootDurationSeconds = 4.0f;
	const float WaypointRefreshSeconds = 0.05f;
	const int MaxWaypoints = 4;

	CombineHudClient? HudClient => CombineHudClient.Current;
	AlertClient? Alerts => AlertClient.Current;
	CombineHudSnapshot? Snapshot => HudClient?.Snapshot;

	bool Visible => CharacterClient.Current is { InMenu: false } && Snapshot is { Enabled: true };

	AlertLevel CurrentAlert => Alerts?.Level ?? AlertLevel.CivilStability;
	string AlertColor => AlertLevelInfo.ColorHex( CurrentAlert );
	string AlertLabel
	{
		get
		{
			var key = AlertLevelInfo.LabelKey( CurrentAlert );
			var phrase = Language.GetPhrase( key );
			return string.IsNullOrEmpty( phrase ) ? key : phrase;
		}
	}

	int LocalHealthPct => Math.Clamp( (int)MathF.Round( CharacterClient.Current?.Health ?? 100f ), 0, 100 );
	string LocalBioClass => LocalHealthPct switch
	{
		< 30 => "critical",
		< 65 => "warn",
		_ => "ok"
	};

	string LocalBioLabel => LocalHealthPct switch
	{
		< 30 => Translate( "hl2.visor.bio_critical" ),
		< 65 => Translate( "hl2.visor.bio_trauma" ),
		_ => Translate( "hl2.visor.bio_optimal" )
	};

	string ClockUtc => DateTime.UtcNow.ToString( "HH:mm" );

	int BootLinesVisible { get; set; }
	List<ProjectedWaypoint> Waypoints { get; } = new();

	bool wasVisible;
	RealTimeSince sinceBoot;
	Vector3 localPos;
	int hudTick;
	TimeSince sinceDistanceUpdate;
	TimeSince sinceWaypointUpdate;

	protected override void OnUpdate()
	{
		var isVis = Visible;
		if ( isVis && !wasVisible )
		{
			sinceBoot = 0;
			BootLinesVisible = 1;
			CombineAudio.PlayTerminalBeep( false );
		}
		else if ( !isVis )
		{
			BootLinesVisible = 0;
			Waypoints.Clear();
		}

		wasVisible = isVis;
		if ( !isVis )
			return;

		var elapsed = (float)sinceBoot;
		var newBoot = elapsed switch
		{
			< 0.45f => 1,
			< 1.05f => 2,
			< 1.75f => 3,
			< BootDurationSeconds => 4,
			_ => 0
		};
		if ( newBoot != BootLinesVisible )
		{
			BootLinesVisible = newBoot;
			hudTick++;
		}

		if ( sinceDistanceUpdate >= 0.4f )
		{
			sinceDistanceUpdate = 0;
			var local = Connection.Local;
			var pawn = local is null
				? null
				: Scene.GetAll<NexusPawn>().FirstOrDefault( p => p.Network.OwnerId == local.Id );
			if ( pawn is not null && pawn.IsValid() )
				localPos = pawn.WorldPosition;
			hudTick++;
		}

		if ( sinceWaypointUpdate >= WaypointRefreshSeconds )
		{
			sinceWaypointUpdate = 0;
			UpdateWaypoints();
		}
	}

	void UpdateWaypoints()
	{
		Waypoints.Clear();
		var snap = Snapshot;
		var cam = Scene.Camera;
		if ( snap is null || cam is null || !cam.IsValid() || snap.Feed.Count == 0 )
			return;

		var added = 0;
		for ( var i = snap.Feed.Count - 1; i >= 0 && added < MaxWaypoints; i-- )
		{
			var entry = snap.Feed[i];
			if ( !entry.HasPosition )
				continue;

			var worldPos = new Vector3( entry.X, entry.Y, entry.Z + 52f );
			var norm = cam.PointToScreenNormal( worldPos, out var isBehind );
			if ( isBehind || norm.x < 0.04f || norm.x > 0.96f || norm.y < 0.06f || norm.y > 0.92f )
				continue;

			Waypoints.Add( new ProjectedWaypoint
			{
				Kind = entry.Kind,
				Tag = WaypointPrefix( entry.Kind ),
				DistanceLabel = FormatDistance( entry ),
				ScreenX = norm.x,
				ScreenY = norm.y
			} );
			added++;
		}

		if ( added > 0 )
			hudTick++;
	}

	static string WaypointPrefix( string kind ) => kind switch
	{
		"biosignal" or "tamper" or "request" or "alert" => Translate( $"hl2.visor.tag.{kind}" ),
		_ => Translate( "hl2.visor.tag.signal" )
	};

	string FormatDistance( CombineFeedEntry entry )
	{
		if ( !entry.HasPosition )
			return "";

		var target = new Vector3( entry.X, entry.Y, entry.Z );
		var meters = (int)MathF.Round( Vector3.DistanceBetween( localPos, target ) / 40f );
		return $"{Math.Max( 0, meters )} m";
	}

	static string ShortBiosignal( string status ) => status switch
	{
		"lost" => Translate( "hl2.visor.unit_lost" ),
		"unconscious" => Translate( "hl2.visor.unit_weak" ),
		_ => Translate( "hl2.visor.unit_active" )
	};

	static string Translate( string key )
	{
		var phrase = Language.GetPhrase( key );
		return string.IsNullOrEmpty( phrase ) ? key : phrase;
	}

	static string FeedTitle( CombineFeedEntry entry ) => Translate( entry.TitleKey, entry.Args );

	static string FeedDetail( CombineFeedEntry entry ) =>
		string.IsNullOrEmpty( entry.DetailKey ) ? entry.Detail : Translate( entry.DetailKey, entry.Args );

	/// <summary>
	/// Translate a feed phrase on this client; argument values starting with <c>#</c> are keys themselves.
	/// </summary>
	static string Translate( string key, Dictionary<string, string> args )
	{
		if ( string.IsNullOrEmpty( key ) )
			return "";

		var data = new Dictionary<string, object>();
		foreach ( var (name, value) in args )
			data[name] = value.StartsWith( '#' ) ? Translate( value[1..] ) : value;

		var phrase = Language.GetPhrase( key, data );
		return string.IsNullOrEmpty( phrase ) ? key : phrase;
	}

	protected override int BuildHash()
	{
		return HashCode.Combine(
			Visible,
			HudClient?.Version ?? -1,
			Alerts?.Version ?? -1,
			CharacterClient.Current?.HealthVersion ?? 0,
			BootLinesVisible,
			hudTick );
	}
}
