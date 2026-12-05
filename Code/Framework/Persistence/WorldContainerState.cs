#nullable enable

using System;

namespace Nexus.Persistence;

/// <summary>
/// Persisted link between a map-placed <see cref="Inventory.WorldContainer"/> and its inventory document.
/// </summary>
public sealed class WorldContainerState
{
	public string Id { get; set; } = "";
	public Guid InventoryId { get; set; }
}
