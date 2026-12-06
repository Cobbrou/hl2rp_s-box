#nullable enable

using System;

namespace Nexus.Economy;

/// <summary>
/// Content registry of all <see cref="VendorDefinition"/> assets under <c>Assets/data/vendors/</c>,
/// indexed by their stable <see cref="VendorDefinition.Id"/>. Built on host and clients.
/// </summary>
public sealed class VendorRegistry
{
	readonly Dictionary<string, VendorDefinition> byId = new( StringComparer.OrdinalIgnoreCase );
	readonly List<string> problems = new();

	public IReadOnlyCollection<VendorDefinition> All => byId.Values;
	public IReadOnlyList<string> Problems => problems;

	public VendorDefinition? Get( string? id )
	{
		return string.IsNullOrEmpty( id ) ? null : byId.GetValueOrDefault( id );
	}

	public static VendorRegistry Load()
	{
		var registry = new VendorRegistry();
		foreach ( var def in ResourceLibrary.GetAll<VendorDefinition>() )
		{
			if ( !ContentId.IsValid( def.Id ) )
			{
				registry.problems.Add( $"Vendor '{def.ResourcePath}' has invalid ID '{def.Id}', skipped" );
				continue;
			}

			if ( !registry.byId.TryAdd( def.Id, def ) )
			{
				registry.problems.Add( $"Duplicate vendor ID '{def.Id}' in '{def.ResourcePath}', skipped" );
				continue;
			}
		}

		return registry;
	}
}
