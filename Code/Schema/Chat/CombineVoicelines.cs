#nullable enable

using System;

namespace Nexus.HL2.Chat;

/// <summary>
/// Predefined Civil Protection / Overwatch voicelines for <c>/v &lt;code&gt;</c> (docs/04-mecaniques.md §2.2).
/// The spoken text lives in <c>hl2.lang</c> (<c>hl2.vo.&lt;code&gt;</c>, with <c>-</c> written <c>_</c>) and is resolved
/// in the host language, like any in-character line.
/// </summary>
public static class CombineVoicelines
{
	static readonly string[] Codes =
	{
		"apply", "citizen", "move", "movealong", "holdit", "getdown", "papers", "isolate", "amputate", "prosecute",
		"restrict", "sweep", "copy", "affirmative", "10-4", "10-20", "code2", "code3", "malcompliance", "help",
		"officerdown", "clear", "investigating", "viscon"
	};

	public static string KeyFor( string code ) => $"hl2.vo.{code.ToLowerInvariant().Replace( '-', '_' )}";

	public static bool TryResolve( string? code, out string phrase )
	{
		var trimmed = code?.Trim() ?? "";
		var known = Codes.FirstOrDefault( c => string.Equals( c, trimmed, StringComparison.OrdinalIgnoreCase ) );
		if ( known is not null )
		{
			phrase = Language.GetPhrase( KeyFor( known ) );
			return true;
		}

		phrase = "";
		return false;
	}

	public static string ListCodes() => string.Join( ", ", Codes.OrderBy( k => k, StringComparer.OrdinalIgnoreCase ) );
}
