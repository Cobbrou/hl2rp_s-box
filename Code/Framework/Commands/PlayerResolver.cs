#nullable enable

using System;
using Nexus.Accounts;

namespace Nexus.Commands;

/// <summary>
/// Finds the online player a staff member means by <c>&lt;player&gt;</c> (docs/08-administration.md §3). Pure functions only.
/// </summary>
public static class PlayerResolver
{
	/// <summary>
	/// Matches, best first: exact SteamID, then exact name, then names containing the query.
	/// More than one result means the query is ambiguous and nothing should happen.
	/// Character (RP) names are added in M1.
	/// </summary>
	public static List<AccountSession> Find( string query, IEnumerable<AccountSession> sessions )
	{
		var online = sessions.ToList();
		query = query.Trim();

		if ( query.Length == 0 )
			return new List<AccountSession>();

		if ( ulong.TryParse( query, out var steamId ) )
		{
			var bySteamId = online.Where( s => s.Account.SteamId == steamId ).ToList();
			if ( bySteamId.Count > 0 )
				return bySteamId;
		}

		var exact = online.Where( s => string.Equals( s.Connection.Name, query, StringComparison.OrdinalIgnoreCase ) ).ToList();
		if ( exact.Count > 0 )
			return exact;

		return online.Where( s => s.Connection.Name.Contains( query, StringComparison.OrdinalIgnoreCase ) ).ToList();
	}
}
