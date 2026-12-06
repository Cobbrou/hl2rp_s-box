#nullable enable

using System;

namespace Nexus.HL2.Combine;

/// <summary>
/// City-wide socio-stability / urban alert level (docs/02-lore-setting.md §3, docs/04-mecaniques.md §4.7).
/// </summary>
public enum AlertLevel
{
	CivilStability = 0,
	Unrest = 1,
	Curfew = 2,
	JudgmentWaiver = 3,
	AutonomousJudgment = 4
}

/// <summary>
/// Stable string IDs, parsing aliases, localization keys and badge colors for <see cref="AlertLevel"/>.
/// </summary>
public static class AlertLevelInfo
{
	public static readonly AlertLevel[] All =
	{
		AlertLevel.CivilStability,
		AlertLevel.Unrest,
		AlertLevel.Curfew,
		AlertLevel.JudgmentWaiver,
		AlertLevel.AutonomousJudgment
	};

	public static string ToId( AlertLevel level ) => level switch
	{
		AlertLevel.Unrest => "unrest",
		AlertLevel.Curfew => "curfew",
		AlertLevel.JudgmentWaiver => "judgment_waiver",
		AlertLevel.AutonomousJudgment => "autonomous_judgment",
		_ => "civil_stability"
	};

	public static string LabelKey( AlertLevel level ) => $"hl2.alert.{ToId( level )}";

	public static string DescriptionKey( AlertLevel level ) => $"hl2.alert.{ToId( level )}.desc";

	public static string ColorHex( AlertLevel level ) => level switch
	{
		AlertLevel.Unrest => "#e5c158",
		AlertLevel.Curfew => "#e88a42",
		AlertLevel.JudgmentWaiver => "#e05248",
		AlertLevel.AutonomousJudgment => "#d92b4b",
		_ => "#5fd0e8"
	};

	public static bool TryParse( string? raw, out AlertLevel level )
	{
		level = AlertLevel.CivilStability;
		if ( string.IsNullOrWhiteSpace( raw ) )
			return false;

		var cleaned = raw.Trim().ToLowerInvariant().Replace( "-", "_" ).Replace( " ", "_" );
		switch ( cleaned )
		{
			case "0":
			case "civil_stability":
			case "stability":
			case "normal":
			case "stabilite":
				level = AlertLevel.CivilStability;
				return true;

			case "1":
			case "unrest":
			case "agitation":
				level = AlertLevel.Unrest;
				return true;

			case "2":
			case "curfew":
			case "couvre_feu":
			case "couvrefeu":
				level = AlertLevel.Curfew;
				return true;

			case "3":
			case "judgment_waiver":
			case "judgment":
			case "jw":
			case "derogation":
				level = AlertLevel.JudgmentWaiver;
				return true;

			case "4":
			case "autonomous_judgment":
			case "autonomous":
			case "aj":
			case "autonome":
				level = AlertLevel.AutonomousJudgment;
				return true;

			default:
				return false;
		}
	}

	public static string ValidValuesList() => "civil_stability, unrest, curfew, judgment_waiver, autonomous_judgment";
}
