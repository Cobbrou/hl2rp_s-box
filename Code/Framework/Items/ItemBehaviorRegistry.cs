#nullable enable

using System;

namespace Nexus.Items;

/// <summary>
/// Indexes every <see cref="ItemBehavior"/> by name. Built on host and clients so the UI and host agree
/// on available item actions and tooltip metadata.
/// </summary>
public sealed class ItemBehaviorRegistry
{
	readonly Dictionary<string, ItemBehavior> byName = new( StringComparer.OrdinalIgnoreCase );
	readonly List<string> problems = new();

	public IReadOnlyList<string> Problems => problems;
	public IReadOnlyCollection<ItemBehavior> All => byName.Values;

	public void Register( ItemBehavior behavior )
	{
		if ( behavior is null || string.IsNullOrWhiteSpace( behavior.Name ) )
		{
			problems.Add( "Attempted to register an item behavior with an empty name, skipped" );
			return;
		}

		if ( !byName.TryAdd( behavior.Name, behavior ) )
			problems.Add( $"Item behavior '{behavior.Name}' is already registered, skipped" );
	}

	public ItemBehavior? Get( string? name )
	{
		return !string.IsNullOrEmpty( name ) && byName.TryGetValue( name, out var behavior ) ? behavior : null;
	}

	public bool Has( string? name ) => !string.IsNullOrEmpty( name ) && byName.ContainsKey( name );
}
