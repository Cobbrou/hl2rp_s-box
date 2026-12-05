#nullable enable

using System;
using Nexus.Items;

namespace Nexus.Inventory;

/// <summary>
/// Client-facing copy of one inventory grid, sent only to connections allowed to view it (<see cref="InventoryNet"/>).
/// </summary>
public sealed class InventorySnapshot
{
	public Guid Id { get; set; }
	public string TitleKey { get; set; } = "ui.inventory.title";
	public int Width { get; set; }
	public int Height { get; set; }
	public bool IsPrimary { get; set; }
	public List<ItemInstance> Items { get; set; } = new();
}
