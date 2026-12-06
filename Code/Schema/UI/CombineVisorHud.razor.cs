#nullable enable

using System;
using Nexus.Characters;
using Nexus.HL2.Combine;
using Nexus.Player;

namespace Nexus.HL2.UI;

/// <summary>
/// Diegetic Civil Protection visor HUD (docs/07-ui-ux.md §1 &amp; §2):
/// subtle cyan corner framing, unit designation, urban alert level, active unit biosignal roster
/// and live tactical feed (/request, biosignal loss, lock tamper) with live distance readouts.
/// Displayed only when the host pushes an enabled <see cref="CombineHudSnapshot"/>.
/// </summary>
[Title( "Combine Visor HUD" ), Category( "Nexus HL2" ), Icon( "visibility" )]
public sealed partial class CombineVisorHud
{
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

	Vector3 localPos;
	int distanceTick;
	TimeSince sinceDistanceUpdate;

	protected override void OnUpdate()
	{
		if ( !Visible )
			return;

		if ( sinceDistanceUpdate >= 0.5f )
		{
			sinceDistanceUpdate = 0;
			var local = Connection.Local;
			var pawn = local is null
				? null
				: Scene.GetAll<NexusPawn>().FirstOrDefault( p => p.Network.OwnerId == local.Id );
			if ( pawn is not null && pawn.IsValid() )
				localPos = pawn.WorldPosition;
			distanceTick++;
		}
	}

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
		"lost" => "PERDU",
		"unconscious" => "FAIBLE",
		_ => "ACTIF"
	};

	protected override int BuildHash()
	{
		return HashCode.Combine( Visible, HudClient?.Version ?? -1, Alerts?.Version ?? -1, distanceTick );
	}
}
