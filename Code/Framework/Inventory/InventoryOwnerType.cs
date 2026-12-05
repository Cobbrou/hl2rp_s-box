#nullable enable

namespace Nexus.Inventory;

/// <summary>
/// What kind of entity owns an <see cref="InventoryRecord"/> (docs/06-modele-donnees.md §3).
/// </summary>
public enum InventoryOwnerType
{
	Character,
	Container,
	Group,
	World
}
