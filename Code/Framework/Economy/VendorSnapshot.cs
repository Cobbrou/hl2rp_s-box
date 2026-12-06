#nullable enable

namespace Nexus.Economy;

/// <summary>
/// Private snapshot sent via targeted RPC to a player browsing a <see cref="WorldVendor"/>.
/// </summary>
public sealed class VendorSnapshot
{
	public string VendorId { get; set; } = "";
	public string DefinitionId { get; set; } = "";
	public string TitleKey { get; set; } = "";
	public string DescriptionKey { get; set; } = "";
	public List<VendorOfferSnapshot> Offers { get; set; } = new();
	public List<VendorSellableSnapshot> Sellables { get; set; } = new();
}
