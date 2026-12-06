#nullable enable

namespace Nexus.Economy;

/// <summary>
/// One item line inside a <see cref="VendorSnapshot"/> sent to a client browsing a vendor.
/// </summary>
public sealed class VendorOfferSnapshot
{
	public string ItemId { get; set; } = "";
	public int BuyPrice { get; set; }
	public int SellPrice { get; set; }

	/// <summary>
	/// Remaining stock (-1 = unlimited).
	/// </summary>
	public int Stock { get; set; }
	public int MaxStock { get; set; }
}
