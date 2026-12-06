#nullable enable

using System;

namespace Nexus.Economy;

/// <summary>
/// One sellable item instance in the browsing player's primary inventory.
/// </summary>
public sealed class VendorSellableSnapshot
{
	public Guid InstanceId { get; set; }
	public string ItemId { get; set; } = "";
	public int Quantity { get; set; }
	public int UnitSellPrice { get; set; }
}
