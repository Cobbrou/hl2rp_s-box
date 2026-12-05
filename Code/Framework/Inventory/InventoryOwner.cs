#nullable enable

namespace Nexus.Inventory;

/// <summary>
/// Identifies who owns an <see cref="InventoryRecord"/>.
/// </summary>
public sealed class InventoryOwner
{
	public InventoryOwnerType Type { get; set; } = InventoryOwnerType.Character;
	public string Id { get; set; } = "";
}
