#nullable enable

namespace Nexus.Factions;

/// <summary>
/// One line of a starting kit (docs/06-modele-donnees.md §5): an item ID and how many units to give.
/// Used by <see cref="FactionDefinition.StartingItems"/> and <see cref="ClassDefinition.ExtraItems"/>.
/// </summary>
public sealed class StartingItem
{
	/// <summary>
	/// Item definition ID, e.g. <c>hl2.stunstick</c>.
	/// </summary>
	[Property] public string Item { get; set; } = "";

	[Property] public int Quantity { get; set; } = 1;
}
