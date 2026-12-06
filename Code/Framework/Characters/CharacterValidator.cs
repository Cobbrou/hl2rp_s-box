#nullable enable

using System;
using System.Text;

namespace Nexus.Characters;

/// <summary>
/// Normalizes and checks the text fields of a character. Pure functions only: account and faction
/// rules (slots, whitelists, models) are checked by <see cref="CharacterService"/>.
/// </summary>
public static class CharacterValidator
{
	/// <summary>
	/// Trim and collapse whitespace; line breaks are not allowed in a name.
	/// </summary>
	public static string NormalizeName( string? name )
	{
		if ( string.IsNullOrWhiteSpace( name ) )
			return "";

		var builder = new StringBuilder( name.Length );
		var pendingSpace = false;

		foreach ( var c in name.Trim() )
		{
			if ( char.IsWhiteSpace( c ) || char.IsControl( c ) )
			{
				pendingSpace = builder.Length > 0;
				continue;
			}

			if ( pendingSpace )
				builder.Append( ' ' );

			builder.Append( c );
			pendingSpace = false;
		}

		return builder.ToString();
	}

	/// <summary>
	/// Trim, unify line breaks, drop other control characters and collapse runs of blank lines.
	/// </summary>
	public static string NormalizeText( string? text )
	{
		if ( string.IsNullOrWhiteSpace( text ) )
			return "";

		var builder = new StringBuilder( text.Length );
		var newlines = 0;

		foreach ( var c in text.Replace( "\r\n", "\n" ).Replace( '\r', '\n' ).Trim() )
		{
			if ( c == '\n' )
			{
				if ( ++newlines <= 2 )
					builder.Append( c );
				continue;
			}

			// Tab is a control character too: turn it into a space before dropping the others.
			if ( c != '\t' && char.IsControl( c ) )
				continue;

			newlines = 0;
			builder.Append( c == '\t' ? ' ' : c );
		}

		return builder.ToString();
	}

	/// <summary>
	/// First <paramref name="maxLength"/> characters of a text on one line, with an ellipsis if it was cut.
	/// </summary>
	public static string Excerpt( string text, int maxLength )
	{
		var line = text.Replace( '\n', ' ' ).Trim();
		return line.Length <= maxLength ? line : line[..maxLength].TrimEnd() + "…";
	}

	/// <summary>
	/// Key used to compare names for uniqueness: case and accents don't make two names different.
	/// </summary>
	public static string NameKey( string name )
	{
		var decomposed = NormalizeName( name ).Normalize( NormalizationForm.FormD );
		var builder = new StringBuilder( decomposed.Length );
		foreach ( var c in decomposed )
		{
			if ( System.Globalization.CharUnicodeInfo.GetUnicodeCategory( c ) != System.Globalization.UnicodeCategory.NonSpacingMark )
				builder.Append( char.ToLowerInvariant( c ) );
		}
		return builder.ToString();
	}

	/// <summary>
	/// Error localization key for a normalized name, or null if it is valid.
	/// Letters, spaces, hyphens, apostrophes and dots; must start and end with a letter.
	/// </summary>
	public static string? CheckName( string name, CharacterSettings rules )
	{
		if ( name.Length < rules.NameMinLength || name.Length > rules.NameMaxLength )
			return "err.character.name_length";

		if ( !char.IsLetter( name[0] ) || !char.IsLetter( name[^1] ) )
			return "err.character.name_chars";

		foreach ( var c in name )
		{
			if ( !char.IsLetter( c ) && c != ' ' && c != '-' && c != '\'' && c != '.' )
				return "err.character.name_chars";
		}

		return null;
	}

	/// <summary>
	/// Error localization key for the other free fields of a request, or null if they are valid.
	/// <paramref name="request"/> must already be normalized.
	/// </summary>
	public static string? CheckDetails( CharacterCreateRequest request, CharacterSettings rules )
	{
		if ( request.Description.Length < rules.DescriptionMinLength || request.Description.Length > rules.DescriptionMaxLength )
			return "err.character.description_length";

		if ( request.Background.Length > rules.BackgroundMaxLength )
			return "err.character.background_length";

		if ( request.Age != 0 && (request.Age < rules.AgeMin || request.Age > rules.AgeMax) )
			return "err.character.age";

		if ( request.HeightCm != 0 && (request.HeightCm < rules.HeightMinCm || request.HeightCm > rules.HeightMaxCm) )
			return "err.character.height";

		return null;
	}

	/// <summary>
	/// The arguments the error messages above expect (limits from the rules).
	/// </summary>
	public static Dictionary<string, string> LimitArgs( CharacterSettings rules ) => new()
	{
		["Min"] = rules.NameMinLength.ToString(),
		["Max"] = rules.NameMaxLength.ToString(),
		["DescMin"] = rules.DescriptionMinLength.ToString(),
		["DescMax"] = rules.DescriptionMaxLength.ToString(),
		["BackgroundMax"] = rules.BackgroundMaxLength.ToString(),
		["AgeMin"] = rules.AgeMin.ToString(),
		["AgeMax"] = rules.AgeMax.ToString(),
		["HeightMin"] = rules.HeightMinCm.ToString(),
		["HeightMax"] = rules.HeightMaxCm.ToString()
	};
}
