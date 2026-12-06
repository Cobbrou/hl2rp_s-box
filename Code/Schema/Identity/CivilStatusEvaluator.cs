#nullable enable

using System;
using Nexus.Characters;

namespace Nexus.HL2.Identity;

/// <summary>
/// Computes a character's <see cref="CivilStatus"/> from <c>Character.Data</c> loyalty points and flags
/// (docs/04-mecaniques.md §4.3). Will read from the Combine Datafile once M5 adds it.
/// </summary>
public static class CivilStatusEvaluator
{
	public const string LoyaltyDataKey = "hl2.loyalty";
	public const string FlagsDataKey = "hl2.flags";
	public const string AnticitizenFlag = "anticitizen";

	public const int LoyalistThreshold = 50;
	public const int CollaboratorThreshold = 150;

	public static int GetLoyaltyPoints( CharacterRecord character )
	{
		return character.Data.TryGetValue( LoyaltyDataKey, out var raw ) && int.TryParse( raw, out var lp ) ? lp : 0;
	}

	public static bool HasFlag( CharacterRecord character, string flag )
	{
		if ( !character.Data.TryGetValue( FlagsDataKey, out var raw ) || string.IsNullOrWhiteSpace( raw ) )
			return false;

		foreach ( var part in raw.Split( ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) )
		{
			if ( string.Equals( part, flag, StringComparison.OrdinalIgnoreCase ) )
				return true;
		}

		return false;
	}

	public static CivilStatus Evaluate( CharacterRecord character )
	{
		if ( HasFlag( character, AnticitizenFlag ) )
			return CivilStatus.Anticitizen;

		var lp = GetLoyaltyPoints( character );
		if ( lp < 0 )
			return CivilStatus.Suspect;
		if ( lp >= CollaboratorThreshold )
			return CivilStatus.RecognizedCollaborator;
		if ( lp >= LoyalistThreshold )
			return CivilStatus.Loyalist;

		return CivilStatus.Citizen;
	}

	public static string GetLabelKey( CivilStatus status ) => status switch
	{
		CivilStatus.Anticitizen => "#hl2.status.anticitizen",
		CivilStatus.Suspect => "#hl2.status.suspect",
		CivilStatus.Loyalist => "#hl2.status.loyalist",
		CivilStatus.RecognizedCollaborator => "#hl2.status.collaborator",
		_ => "#hl2.status.citizen"
	};
}
