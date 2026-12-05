#nullable enable

using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace Nexus.Inventory;

/// <summary>
/// Client-side copy of the inventories this player is allowed to view (primary + optional secondary).
/// Read by the UI; never mutated locally — all changes go through <see cref="InventoryNet"/>.
/// Added to the NexusServer object on every machine.
/// </summary>
[Title( "Inventory Client" ), Category( "Nexus" ), Icon( "inventory_2" )]
public sealed class InventoryClient : Component
{
	public static InventoryClient? Current => Game.ActiveScene?.Get<InventoryClient>();

	public InventorySnapshot? Primary { get; private set; }
	public InventorySnapshot? Secondary { get; private set; }

	/// <summary>
	/// Bumped whenever either snapshot changes, for UI build hashes.
	/// </summary>
	public int Version { get; private set; }

	/// <summary>
	/// Bumped when the host opens a secondary inventory, so the UI automatically opens the inventory screen.
	/// </summary>
	public int SecondaryOpenCount { get; private set; }

	internal void ApplySnapshot( string json )
	{
		try
		{
			var snapshot = JsonSerializer.Deserialize<InventorySnapshot>( json );
			if ( snapshot is null )
				return;

			if ( snapshot.IsPrimary )
			{
				Primary = snapshot;
			}
			else
			{
				var wasDifferent = Secondary?.Id != snapshot.Id;
				Secondary = snapshot;
				if ( wasDifferent )
					SecondaryOpenCount++;
			}

			Version++;
		}
		catch ( JsonException e )
		{
			Log.Warning( $"[Nexus] Bad inventory snapshot from host: {e.Message}" );
		}
	}

	internal void ApplyCloseSecondary()
	{
		if ( Secondary is null )
			return;

		Secondary = null;
		Version++;
	}

	internal void ApplyClear()
	{
		Primary = null;
		Secondary = null;
		Version++;
	}
}
