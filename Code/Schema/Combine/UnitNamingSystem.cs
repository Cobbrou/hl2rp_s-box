#nullable enable

using System;
using System.Globalization;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Factions;
using Nexus.Player;

namespace Nexus.HL2.Combine;

/// <summary>
/// Generates and maintains Civil Protection unit designations (e.g. <c>C45.i4.UNION-312</c>) from
/// <see cref="FactionDefinition.NameFormat"/> and applies the Combine gas-mask voice filter on pawns
/// (docs/03-factions-classes.md §2.3, docs/06-modele-donnees.md §2 &amp; §5).
/// </summary>
public sealed class UnitNamingSystem : GameObjectSystem<UnitNamingSystem>, ICharacterHooks
{
	public const string UnitNameDataKey = "hl2.unitName";
	public const string UnitDigitsDataKey = "hl2.unitDigits";
	public const string CityCodeWorldKey = "hl2.cityCode";
	public const string DefaultCityCode = "C45";

	public const string UnitNameTag = "hl2.unit_name";
	public const string MaskVoiceTag = "hl2.mask_voice";
	public const string CombineTag = "hl2.combine";

	const int MinDigits = 100;
	const int MaxDigitsExclusive = 1000;
	const int RandomAttempts = 48;

	readonly HashSet<string> usedDigits = new( StringComparer.Ordinal );

	public UnitNamingSystem( Scene scene ) : base( scene )
	{
	}

	/// <summary>
	/// The generated unit designation of <paramref name="character"/>, or null if it has none.
	/// </summary>
	public static string? GetUnitName( CharacterRecord character )
	{
		return character.Data.TryGetValue( UnitNameDataKey, out var name ) && !string.IsNullOrWhiteSpace( name ) ? name : null;
	}

	/// <summary>
	/// Active city designation (configurable via <c>WorldState.Data["hl2.cityCode"]</c>, default <c>C45</c>).
	/// </summary>
	public string GetCityCode()
	{
		var server = Scene.Get<NexusServer>();
		if ( server?.WorldState?.State.Data.TryGetValue( CityCodeWorldKey, out var code ) == true && !string.IsNullOrWhiteSpace( code ) )
			return code.Trim();

		return DefaultCityCode;
	}

	void ICharacterHooks.OnCharacterIndexed( CharacterRecord character )
	{
		if ( character.Data.TryGetValue( UnitDigitsDataKey, out var digits ) && !string.IsNullOrWhiteSpace( digits ) )
			usedDigits.Add( digits );
	}

	void ICharacterHooks.OnCharacterCreated( AccountSession account, CharacterRecord character )
	{
		EnsureOrClearUnitName( character, account.Connection, notify: true );
	}

	void ICharacterHooks.OnCharacterLoaded( AccountSession account, CharacterRecord character )
	{
		EnsureOrClearUnitName( character, account.Connection, notify: false );
		ApplyVoiceFilter( account.Connection, character );
	}

	void ICharacterHooks.OnCharacterFactionChanged( AccountSession account, CharacterRecord character, string previousFaction )
	{
		EnsureOrClearUnitName( character, account.Connection, notify: true );
		ApplyVoiceFilter( account.Connection, character );
	}

	void ICharacterHooks.OnCharacterRankChanged( CharacterRecord character, string? previousRank )
	{
		EnsureOrClearUnitName( character, connection: null, notify: false );
	}

	void ICharacterHooks.OnCharacterClassChanged( CharacterRecord character, string? previousClass )
	{
		EnsureOrClearUnitName( character, connection: null, notify: false );
	}

	string? ICharacterHooks.GetDisplayName( CharacterRecord character )
	{
		return GetUnitName( character );
	}

	void EnsureOrClearUnitName( CharacterRecord character, Connection? connection, bool notify )
	{
		var server = Scene.Get<NexusServer>();
		var faction = server?.Factions?.Get( character.Faction );
		if ( server is null || faction is null )
			return;

		if ( !faction.HasTag( UnitNameTag ) )
		{
			character.Data.Remove( UnitNameDataKey );
			return;
		}

		if ( !character.Data.TryGetValue( UnitDigitsDataKey, out var digits ) || string.IsNullOrWhiteSpace( digits ) )
		{
			digits = GenerateDigits( Game.Random );
			character.Data[UnitDigitsDataKey] = digits;
			usedDigits.Add( digits );
		}

		var formatted = FormatUnitName( faction, character, digits, GetCityCode() );
		var previous = GetUnitName( character );
		character.Data[UnitNameDataKey] = formatted;

		if ( !string.Equals( previous, formatted, StringComparison.Ordinal ) )
		{
			server.Logger?.Write( "hl2.unit.named", $"Unit designation for {character.Name}: {formatted}",
				new LogActor { SteamId = character.OwnerSteamId, CharacterId = character.Id, Name = character.Name },
				payload: new Dictionary<string, object?> { ["unitName"] = formatted, ["digits"] = digits, ["rank"] = character.Rank, ["division"] = character.Class } );

			if ( notify && connection is not null && connection.IsActive )
				server.Notify( connection, "hl2.unit.assigned", new Dictionary<string, string> { ["Unit"] = formatted } );
		}
	}

	void ApplyVoiceFilter( Connection connection, CharacterRecord character )
	{
		var server = Scene.Get<NexusServer>();
		var pawn = server?.Pawns?.Get( connection );
		var faction = server?.Factions?.Get( character.Faction );
		if ( pawn is null || !pawn.IsValid() || faction is null )
			return;

		pawn.VoiceFilter = faction.HasTag( MaskVoiceTag ) ? ProximityVoice.CombineMaskFilter : "";
	}

	public static string FormatUnitName( FactionDefinition faction, CharacterRecord character, string digits, string cityCode )
	{
		var template = string.IsNullOrWhiteSpace( faction.NameFormat ) ? "{city}.{rank}.{division}-{digits:3}" : faction.NameFormat;
		var rankCode = FormatRankCode( character.Rank );
		var divisionCode = string.IsNullOrWhiteSpace( character.Class ) ? "" : character.Class.Trim().ToUpperInvariant();

		var paddedDigits = digits;
		if ( int.TryParse( digits, out var numeric ) )
			paddedDigits = numeric.ToString( "000", CultureInfo.InvariantCulture );

		var result = template
			.Replace( "{city}", cityCode, StringComparison.OrdinalIgnoreCase )
			.Replace( "{rank}", rankCode, StringComparison.OrdinalIgnoreCase )
			.Replace( "{division}", divisionCode, StringComparison.OrdinalIgnoreCase )
			.Replace( "{digits:3}", paddedDigits, StringComparison.OrdinalIgnoreCase )
			.Replace( "{digits}", paddedDigits, StringComparison.OrdinalIgnoreCase );

		// Collapse missing optional segments cleanly (e.g. "C45.RCT.-312" -> "C45.RCT-312").
		while ( result.Contains( "..", StringComparison.Ordinal ) )
			result = result.Replace( "..", ".", StringComparison.Ordinal );

		result = result.Replace( ".-", "-", StringComparison.Ordinal ).Replace( "-.", "-", StringComparison.Ordinal );
		return result.Trim( '.', '-' );
	}

	static string FormatRankCode( string? rankId )
	{
		if ( string.IsNullOrWhiteSpace( rankId ) )
			return "UNIT";

		return rankId.Trim().ToLowerInvariant() switch
		{
			"rct" => "RCT",
			"i5" => "i5",
			"i4" => "i4",
			"i3" => "i3",
			"i2" => "i2",
			"i1" => "i1",
			"ofc" => "OfC",
			"epu" => "EpU",
			"dvl" => "DvL",
			"sec" => "SeC",
			var other => other.ToUpperInvariant()
		};
	}

	string GenerateDigits( Random random )
	{
		for ( var i = 0; i < RandomAttempts; i++ )
		{
			var candidate = random.Next( MinDigits, MaxDigitsExclusive ).ToString( "000", CultureInfo.InvariantCulture );
			if ( !usedDigits.Contains( candidate ) )
				return candidate;
		}

		var start = random.Next( MinDigits, MaxDigitsExclusive );
		for ( var offset = 0; offset < MaxDigitsExclusive - MinDigits; offset++ )
		{
			var num = MinDigits + (start - MinDigits + offset) % (MaxDigitsExclusive - MinDigits);
			var candidate = num.ToString( "000", CultureInfo.InvariantCulture );
			if ( !usedDigits.Contains( candidate ) )
				return candidate;
		}

		return random.Next( MinDigits, MaxDigitsExclusive ).ToString( "000", CultureInfo.InvariantCulture );
	}
}
