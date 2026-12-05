#nullable enable

using System.Text.RegularExpressions;

namespace Nexus;

/// <summary>
/// Rules for stable content IDs (docs/11-conventions.md §7): <c>namespace.name</c>, lowercase, digits and underscores.
/// </summary>
public static class ContentId
{
	static readonly Regex Pattern = new( "^[a-z0-9_]+(\\.[a-z0-9_]+)+$", RegexOptions.CultureInvariant );
	static readonly Regex LocalPattern = new( "^[a-z0-9_]+$", RegexOptions.CultureInvariant );

	/// <summary>
	/// A global content ID such as <c>hl2.citizen</c>.
	/// </summary>
	public static bool IsValid( string? id ) => !string.IsNullOrEmpty( id ) && Pattern.IsMatch( id );

	/// <summary>
	/// An ID that only has to be unique inside its parent, such as a rank (<c>i4</c>).
	/// </summary>
	public static bool IsValidLocal( string? id ) => !string.IsNullOrEmpty( id ) && LocalPattern.IsMatch( id );
}
