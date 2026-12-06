#nullable enable

namespace Nexus.Economy;

/// <summary>
/// One item line offered or purchased by a <see cref="VendorDefinition"/> (docs/04-mecaniques.md §5.3).
/// </summary>
public sealed class VendorItemEntry
{
	/// <summary>
	/// Stable <see cref="Items.ItemDefinition.Id"/>, e.g. <c>hl2.water</c>.
	/// </summary>
	[Property] public string ItemId { get; set; } = "";

	/// <summary>
	/// Price paid by a player to buy one unit (0 = vendor does not sell this item).
	/// </summary>
	[Property] public int BuyPrice { get; set; }

	/// <summary>
	/// Price paid by the vendor to buy one unit from a player (0 = vendor does not buy this item).
	/// </summary>
	[Property] public int SellPrice { get; set; }

	/// <summary>
	/// Maximum stock held by the vendor (-1 = unlimited).
	/// </summary>
	[Property] public int MaxStock { get; set; } = -1;

	/// <summary>
	/// Seconds between automatic restock ticks when stock is below <see cref="MaxStock"/> (0 = never restocks).
	/// </summary>
	[Property] public float RestockIntervalSeconds { get; set; } = 600f;

	/// <summary>
	/// Units added per restock tick.
	/// </summary>
	[Property] public int RestockAmount { get; set; } = 1;
}
