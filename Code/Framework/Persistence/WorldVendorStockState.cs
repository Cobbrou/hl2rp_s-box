#nullable enable

namespace Nexus.Persistence;

/// <summary>
/// Persisted remaining stock of a single item definition on a <see cref="WorldVendorState"/>.
/// </summary>
public sealed class WorldVendorStockState
{
	public string Definition { get; set; } = "";
	public int Qty { get; set; }
}
