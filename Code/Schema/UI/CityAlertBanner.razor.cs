#nullable enable

using System;
using Nexus.Characters;
using Nexus.HL2.Combine;

namespace Nexus.HL2.UI;

/// <summary>
/// City-wide Overwatch socio-stability broadcast banner (docs/02-lore-setting.md §3).
/// Briefly announces urban alert transitions to every player (citizens and Combine alike), and keeps a
/// discreet top indicator visible to citizens whenever the City is above <see cref="AlertLevel.CivilStability"/>.
/// </summary>
[Title( "City Alert Banner" ), Category( "Nexus HL2" ), Icon( "campaign" )]
public sealed partial class CityAlertBanner
{
	const float BannerDurationSeconds = 7.5f;

	AlertClient? Alerts => AlertClient.Current;
	bool Visible => CharacterClient.Current is { InMenu: false } && Alerts is not null;
	bool HasCombineVisor => CombineHudClient.Current?.Snapshot is { Enabled: true };

	AlertLevel CurrentAlert => Alerts?.Level ?? AlertLevel.CivilStability;
	string AlertColor => AlertLevelInfo.ColorHex( CurrentAlert );
	string AlertLabel => Translate( AlertLevelInfo.LabelKey( CurrentAlert ) );
	string AlertDesc => Translate( AlertLevelInfo.DescriptionKey( CurrentAlert ) );

	bool ShowBroadcastBanner => bannerActive && sinceBroadcast < BannerDurationSeconds;
	bool ShowPersistentStrip => !HasCombineVisor && CurrentAlert > AlertLevel.CivilStability;

	int lastVersion = -1;
	bool bannerActive;
	RealTimeSince sinceBroadcast = 999f;
	int bannerTick;

	protected override void OnUpdate()
	{
		var version = Alerts?.Version ?? -1;
		if ( version != lastVersion )
		{
			// Skip initial sync banner on join unless alert is already escalated.
			var wasInitialized = lastVersion >= 0;
			lastVersion = version;
			if ( wasInitialized || CurrentAlert > AlertLevel.CivilStability )
			{
				bannerActive = true;
				sinceBroadcast = 0;
				bannerTick++;
			}
		}

		if ( bannerActive && sinceBroadcast >= BannerDurationSeconds )
		{
			bannerActive = false;
			bannerTick++;
		}
	}

	static string Translate( string key )
	{
		var phrase = Language.GetPhrase( key );
		return string.IsNullOrEmpty( phrase ) ? key : phrase;
	}

	protected override int BuildHash()
	{
		return HashCode.Combine( Visible, HasCombineVisor, Alerts?.Version ?? -1, bannerActive, bannerTick );
	}
}
