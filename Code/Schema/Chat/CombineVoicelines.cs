#nullable enable

using System;

namespace Nexus.HL2.Chat;

/// <summary>
/// Predefined Civil Protection / Overwatch voicelines for <c>/v &lt;code&gt;</c> (docs/04-mecaniques.md §2.2).
/// </summary>
public static class CombineVoicelines
{
	static readonly Dictionary<string, string> Lines = new( StringComparer.OrdinalIgnoreCase )
	{
		["apply"] = "Citoyen, présentez votre CID immédiatement.",
		["citizen"] = "Citoyen !",
		["move"] = "Circulez !",
		["movealong"] = "Circulez, il n'y a rien à voir.",
		["holdit"] = "Halte ! Ne bougez plus !",
		["getdown"] = "À terre ! Tout de suite !",
		["papers"] = "Papiers d'identification. Maintenant.",
		["isolate"] = "Isoler le sujet.",
		["amputate"] = "Autorisation d'amputer.",
		["prosecute"] = "Poursuite engagée.",
		["restrict"] = "Zone restreinte. Reculez immédiatement.",
		["sweep"] = "Balayage du secteur en cours.",
		["copy"] = "Bien reçu.",
		["affirmative"] = "Affirmatif.",
		["10-4"] = "10-4, reçu.",
		["10-20"] = "Demande de position 10-20.",
		["code2"] = "Code 2, patrouille normale.",
		["code3"] = "Code 3, intervention urgente demandée !",
		["malcompliance"] = "Verdict de malconformité émis.",
		["help"] = "Demande de renforts immédiate !",
		["officerdown"] = "Unité à terre ! Renforts requis !",
		["clear"] = "Secteur dégagé.",
		["investigating"] = "Inspection du secteur en cours.",
		["viscon"] = "Contact visuel confirmé sur le suspect."
	};

	public static bool TryResolve( string? code, out string phrase )
	{
		if ( !string.IsNullOrWhiteSpace( code ) && Lines.TryGetValue( code.Trim(), out var found ) )
		{
			phrase = found;
			return true;
		}

		phrase = "";
		return false;
	}

	public static string ListCodes() => string.Join( ", ", Lines.Keys.OrderBy( k => k, StringComparer.OrdinalIgnoreCase ) );
}
