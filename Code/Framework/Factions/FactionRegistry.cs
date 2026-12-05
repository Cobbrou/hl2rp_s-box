#nullable enable

using System;

namespace Nexus.Factions;

/// <summary>
/// Every valid <see cref="FactionDefinition"/> of the game, indexed by ID. Built on host and clients alike
/// from the loaded resources; invalid definitions are skipped and reported in <see cref="Problems"/>.
/// </summary>
public sealed class FactionRegistry
{
	readonly Dictionary<string, FactionDefinition> byId = new( StringComparer.OrdinalIgnoreCase );
	readonly List<FactionDefinition> ordered = new();
	readonly List<string> problems = new();

	/// <summary>
	/// Build a registry from every faction resource the engine has loaded.
	/// </summary>
	public static FactionRegistry Load() => new( ResourceLibrary.GetAll<FactionDefinition>() );

	public FactionRegistry( IEnumerable<FactionDefinition> definitions )
	{
		foreach ( var definition in definitions.Where( d => d is not null ).OrderBy( d => d.Id, StringComparer.Ordinal ) )
		{
			if ( !Validate( definition ) )
				continue;

			if ( !byId.TryAdd( definition.Id, definition ) )
			{
				problems.Add( $"{definition.ResourcePath}: faction ID '{definition.Id}' is already used, skipped" );
				continue;
			}

			ordered.Add( definition );
		}

		var defaults = ordered.Where( f => f.IsDefault ).ToList();
		if ( defaults.Count != 1 )
			problems.Add( $"Expected exactly one default faction, found {defaults.Count}" );

		Default = defaults.FirstOrDefault() ?? ordered.FirstOrDefault( f => !f.RequiresWhitelist );
	}

	/// <summary>
	/// Default faction first, then by ID.
	/// </summary>
	public IReadOnlyList<FactionDefinition> All => ordered.OrderByDescending( f => f == Default ).ToList();

	/// <summary>
	/// The faction new players see first. Null only if no faction is open to everyone.
	/// </summary>
	public FactionDefinition? Default { get; }

	/// <summary>
	/// Why some definitions were skipped or look wrong. Meant for the server log.
	/// </summary>
	public IReadOnlyList<string> Problems => problems;

	public FactionDefinition? Get( string? id )
	{
		return id is not null && byId.TryGetValue( id, out var faction ) ? faction : null;
	}

	bool Validate( FactionDefinition definition )
	{
		var where = definition.ResourcePath;

		if ( !ContentId.IsValid( definition.Id ) )
		{
			problems.Add( $"{where}: invalid faction ID '{definition.Id}' (expected namespace.name), skipped" );
			return false;
		}

		if ( definition.Models.Count( m => m is not null ) == 0 )
			problems.Add( $"{where}: faction {definition.Id} offers no model" );

		CheckLocalIds( where, "class", definition.Classes.Select( c => c.Id ) );
		CheckLocalIds( where, "rank", definition.Ranks.Select( r => r.Id ) );

		var orders = definition.Ranks.GroupBy( r => r.Order ).Where( g => g.Count() > 1 ).Select( g => g.Key ).ToList();
		if ( orders.Count > 0 )
			problems.Add( $"{where}: several ranks share the order {string.Join( ", ", orders )}" );

		return true;
	}

	void CheckLocalIds( string where, string kind, IEnumerable<string> ids )
	{
		var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var id in ids )
		{
			if ( !ContentId.IsValidLocal( id ) )
				problems.Add( $"{where}: invalid {kind} ID '{id}'" );
			else if ( !seen.Add( id ) )
				problems.Add( $"{where}: duplicate {kind} ID '{id}'" );
		}
	}
}
