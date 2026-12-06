#nullable enable

using System;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Factions;

namespace Nexus;

/// <summary>
/// Resolves a player's effective role and permission nodes. Host only.
/// Nodes come from the account role, plus the faction, class and rank of the character being played.
/// </summary>
public sealed class PermissionService
{
	readonly HashSet<ulong> owners;
	readonly bool localHostIsOwner;
	readonly Dictionary<string, List<string>> nodesByRole = new( StringComparer.OrdinalIgnoreCase );
	readonly FactionRegistry factions;
	readonly Dictionary<string, RoleDefinition> roles;

	/// <param name="config">Owners and role definitions.</param>
	/// <param name="factions">Faction content, for character nodes.</param>
	/// <param name="localHostIsOwner">Give the owner role to the hosting connection (editor and demo modes only).</param>
	public PermissionService( ServerConfig config, FactionRegistry factions, bool localHostIsOwner )
	{
		this.factions = factions;
		owners = config.Owners.ToHashSet();
		this.localHostIsOwner = localHostIsOwner;

		roles = config.Roles
			.Where( r => !string.IsNullOrWhiteSpace( r.Name ) )
			.GroupBy( r => r.Name, StringComparer.OrdinalIgnoreCase )
			.ToDictionary( g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase );

		foreach ( var role in roles.Values )
		{
			nodesByRole[role.Name] = CollectNodes( role, roles );
		}
	}

	static List<string> CollectNodes( RoleDefinition role, Dictionary<string, RoleDefinition> roles )
	{
		var nodes = new List<string>();
		var visited = new HashSet<string>( StringComparer.OrdinalIgnoreCase );

		for ( var current = role; current is not null && visited.Add( current.Name ); )
		{
			nodes.AddRange( current.Permissions );
			current = current.Inherits is not null && roles.TryGetValue( current.Inherits, out var parent ) ? parent : null;
		}

		return nodes;
	}

	/// <summary>
	/// The role that applies right now. Owner comes only from the config (or the local host outside a
	/// dedicated server); an "owner" stored in an account is ignored. Unknown roles fall back to user.
	/// </summary>
	public string GetRole( AccountSession session )
	{
		if ( owners.Contains( session.Account.SteamId ) )
			return RoleDefinition.Owner;

		if ( localHostIsOwner && session.Connection.IsHost )
			return RoleDefinition.Owner;

		var stored = session.Account.Role;
		if ( string.Equals( stored, RoleDefinition.Owner, StringComparison.OrdinalIgnoreCase ) || !nodesByRole.ContainsKey( stored ) )
			return RoleDefinition.User;

		return stored;
	}

	/// <summary>
	/// Does the player have <paramref name="node"/>, through their role or the character they play?
	/// </summary>
	public bool Has( AccountSession session, CharacterRecord? character, string node )
	{
		if ( nodesByRole.TryGetValue( GetRole( session ), out var nodes ) && nodes.Any( granted => PermissionNode.Matches( granted, node ) ) )
			return true;

		return character is not null && GetCharacterNodes( character ).Any( granted => PermissionNode.Matches( granted, node ) );
	}

	/// <summary>
	/// Nodes granted by the character's faction, class and rank. Unknown IDs grant nothing.
	/// </summary>
	public IEnumerable<string> GetCharacterNodes( CharacterRecord character )
	{
		var faction = factions.Get( character.Faction );
		if ( faction is null )
			return Array.Empty<string>();

		var nodes = new List<string>( faction.Permissions );
		if ( faction.FindClass( character.Class ) is { } characterClass )
			nodes.AddRange( characterClass.Permissions );
		if ( faction.FindRank( character.Rank ) is { } rank )
			nodes.AddRange( rank.Permissions );
		return nodes;
	}

	public bool RoleExists( string role ) => nodesByRole.ContainsKey( role );

	/// <summary>
	/// The role of an account that may be offline: same rules as <see cref="GetRole"/>, without the local host case.
	/// </summary>
	public string GetStoredRole( AccountRecord account )
	{
		if ( owners.Contains( account.SteamId ) )
			return RoleDefinition.Owner;

		var stored = account.Role;
		if ( string.Equals( stored, RoleDefinition.Owner, StringComparison.OrdinalIgnoreCase ) || !nodesByRole.ContainsKey( stored ) )
			return RoleDefinition.User;

		return stored;
	}

	/// <summary>
	/// Depth of a role in its inheritance chain: <c>user</c> 0, <c>moderator</c> 1… Owner is always the highest.
	/// Used so staff can only sanction roles below their own.
	/// </summary>
	public int RoleLevel( string role )
	{
		if ( string.Equals( role, RoleDefinition.Owner, StringComparison.OrdinalIgnoreCase ) )
			return int.MaxValue;

		var level = 0;
		var visited = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		for ( var current = roles.GetValueOrDefault( role ); current?.Inherits is not null && visited.Add( current.Name ); )
		{
			level++;
			current = roles.GetValueOrDefault( current.Inherits );
		}

		return level;
	}

	/// <summary>
	/// True if a player with <paramref name="callerRole"/> may kick or ban one with <paramref name="targetRole"/>:
	/// strictly higher role, or owner.
	/// </summary>
	public bool Outranks( string callerRole, string targetRole )
	{
		if ( string.Equals( targetRole, RoleDefinition.Owner, StringComparison.OrdinalIgnoreCase ) )
			return false;

		return RoleLevel( callerRole ) > RoleLevel( targetRole );
	}
}
