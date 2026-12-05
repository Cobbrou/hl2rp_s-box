#nullable enable

using System;

namespace Nexus.Items;

/// <summary>
/// Every valid <see cref="ItemDefinition"/> of the game, indexed by ID. Built on host and clients alike
/// from the loaded resources; invalid definitions are skipped and reported in <see cref="Problems"/>.
/// </summary>
public sealed class ItemRegistry
{
	readonly Dictionary<string, ItemDefinition> byId = new( StringComparer.OrdinalIgnoreCase );
	readonly List<ItemDefinition> ordered = new();
	readonly List<string> problems = new();

	/// <summary>
	/// Build a registry from every item resource the engine has loaded.
	/// </summary>
	public static ItemRegistry Load( ItemBehaviorRegistry? behaviors = null )
	{
		return new ItemRegistry( ResourceLibrary.GetAll<ItemDefinition>(), behaviors );
	}

	public ItemRegistry( IEnumerable<ItemDefinition> definitions, ItemBehaviorRegistry? behaviors = null )
	{
		foreach ( var definition in definitions.Where( d => d is not null ).OrderBy( d => d.Id, StringComparer.Ordinal ) )
		{
			if ( !Validate( definition, behaviors ) )
				continue;

			if ( !byId.TryAdd( definition.Id, definition ) )
			{
				problems.Add( $"{definition.ResourcePath}: item ID '{definition.Id}' is already used, skipped" );
				continue;
			}

			ordered.Add( definition );
		}
	}

	public IReadOnlyList<ItemDefinition> All => ordered;

	/// <summary>
	/// Why some definitions were skipped or look wrong. Meant for the server log.
	/// </summary>
	public IReadOnlyList<string> Problems => problems;

	public ItemDefinition? Get( string? id )
	{
		return !string.IsNullOrEmpty( id ) && byId.TryGetValue( id, out var definition ) ? definition : null;
	}

	/// <summary>
	/// Resolve an item by exact ID or unambiguous local suffix (e.g. <c>water</c> → <c>hl2.water</c>).
	/// </summary>
	public ItemDefinition? Find( string? query, out List<ItemDefinition> matches )
	{
		matches = new List<ItemDefinition>();
		if ( string.IsNullOrWhiteSpace( query ) )
			return null;

		if ( byId.TryGetValue( query, out var exact ) )
		{
			matches.Add( exact );
			return exact;
		}

		var suffix = "." + query;
		foreach ( var item in ordered )
		{
			if ( item.Id.EndsWith( suffix, StringComparison.OrdinalIgnoreCase ) )
				matches.Add( item );
		}

		return matches.Count == 1 ? matches[0] : null;
	}

	bool Validate( ItemDefinition definition, ItemBehaviorRegistry? behaviors )
	{
		var where = definition.ResourcePath;

		if ( !ContentId.IsValid( definition.Id ) )
		{
			problems.Add( $"{where}: invalid item ID '{definition.Id}' (expected namespace.name), skipped" );
			return false;
		}

		if ( definition.Width < 1 || definition.Height < 1 )
		{
			problems.Add( $"{where}: item {definition.Id} has invalid size {definition.Width}x{definition.Height}, skipped" );
			return false;
		}

		if ( definition.MaxStack < 1 )
		{
			problems.Add( $"{where}: item {definition.Id} has invalid MaxStack {definition.MaxStack}, skipped" );
			return false;
		}

		if ( behaviors is not null && !behaviors.Has( definition.Behavior ) )
			problems.Add( $"{where}: item {definition.Id} references unknown behavior '{definition.Behavior}'" );

		return true;
	}
}
