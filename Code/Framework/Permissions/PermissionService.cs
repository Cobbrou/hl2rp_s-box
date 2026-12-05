#nullable enable

using System;
using Nexus.Accounts;

namespace Nexus;

/// <summary>
/// Resolves a player's effective role and permission nodes. Host only.
/// Today only account roles grant nodes; faction, class and rank nodes are added in M1.
/// </summary>
public sealed class PermissionService
{
	readonly HashSet<ulong> owners;
	readonly bool localHostIsOwner;
	readonly Dictionary<string, List<string>> nodesByRole = new( StringComparer.OrdinalIgnoreCase );

	/// <param name="config">Owners and role definitions.</param>
	/// <param name="localHostIsOwner">Give the owner role to the hosting connection (editor and demo modes only).</param>
	public PermissionService( ServerConfig config, bool localHostIsOwner )
	{
		owners = config.Owners.ToHashSet();
		this.localHostIsOwner = localHostIsOwner;

		var roles = config.Roles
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

	public bool Has( AccountSession session, string node )
	{
		if ( !nodesByRole.TryGetValue( GetRole( session ), out var nodes ) )
			return false;

		return nodes.Any( granted => PermissionNode.Matches( granted, node ) );
	}

	public bool RoleExists( string role ) => nodesByRole.ContainsKey( role );
}
