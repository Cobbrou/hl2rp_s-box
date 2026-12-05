#nullable enable

using System;
using Nexus.Items;

namespace Nexus.Inventory;

/// <summary>
/// Persisted grid inventory (docs/06-modele-donnees.md §3). Private: never put it in a [Sync].
/// Replicated only to connections currently viewing it via targeted RPC (<see cref="InventoryNet"/>).
/// </summary>
public sealed class InventoryRecord
{
	public const int CurrentSchemaVersion = 1;

	public int SchemaVersion { get; set; } = CurrentSchemaVersion;
	public Guid Id { get; set; } = Guid.NewGuid();
	public InventoryOwner Owner { get; set; } = new();
	public int Width { get; set; } = 6;
	public int Height { get; set; } = 4;
	public List<ItemInstance> Items { get; set; } = new();
}
