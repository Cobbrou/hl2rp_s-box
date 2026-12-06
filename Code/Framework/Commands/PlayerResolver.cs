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
	/// Matches, best first: <c>#connectionId</c>, exact SteamID, then exact Steam or character name, then Steam or character names
	/// containing the query. More than one result means the query is ambiguous and nothing should happen.
	/// <paramref name="characterName"/> gives the name of the character a session plays, or null.
	/// </summary>
	public static List<AccountSession> Find( string query, IEnumerable<AccountSession> sessions, Func<AccountSession, string?>? characterName = null )
	{
		var online = sessions.ToList();
		query = query.Trim();

		if ( query.Length == 0 )
			return new List<AccountSession>();

		// "#<connection id>": exactly one connection, even when local instances share a SteamID (admin panel).
		if ( query.StartsWith( '#' ) )
		{
			return Guid.TryParse( query[1..], out var connectionId )
				? online.Where( s => s.Connection.Id == connectionId ).ToList()
				: new List<AccountSession>();
		}

		if ( ulong.TryParse( query, out var steamId ) )
		{
			var bySteamId = online.Where( s => s.Account.SteamId == steamId ).ToList();
			if ( bySteamId.Count > 0 )
				return bySteamId;
		}

		var exact = online.Where( s => Names( s, characterName ).Any( n => string.Equals( n, query, StringComparison.OrdinalIgnoreCase ) ) ).ToList();
		if ( exact.Count > 0 )
			return exact;

		return online.Where( s => Names( s, characterName ).Any( n => n.Contains( query, StringComparison.OrdinalIgnoreCase ) ) ).ToList();
	}

	static IEnumerable<string> Names( AccountSession session, Func<AccountSession, string?>? characterName )
	{
		yield return session.Connection.Name;

		var name = characterName?.Invoke( session );
		if ( !string.IsNullOrEmpty( name ) )
			yield return name;
	}
}
