#nullable enable

using System;

namespace Nexus;

/// <summary>
/// Matching rules for permission nodes. Pure functions only.
/// </summary>
public static class PermissionNode
{
	/// <summary>
	/// Does <paramref name="granted"/> (possibly a wildcard) cover <paramref name="node"/>?
	/// <c>*</c> covers everything; <c>a.b.*</c> covers <c>a.b.c</c> and <c>a.b.c.d</c> but not <c>a.b</c>.
	/// </summary>
	public static bool Matches( string granted, string node )
	{
		if ( granted == "*" )
			return true;

		if ( granted.EndsWith( ".*", StringComparison.Ordinal ) )
		{
			var prefix = granted[..^1]; // keep the trailing dot
			return node.StartsWith( prefix, StringComparison.OrdinalIgnoreCase ) && node.Length > prefix.Length;
		}

		return string.Equals( granted, node, StringComparison.OrdinalIgnoreCase );
	}
}
