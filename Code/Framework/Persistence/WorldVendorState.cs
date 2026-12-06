#nullable enable

namespace Nexus.Persistence;

/// <summary>
/// Persisted stock snapshot for one vendor placed in a map (docs/06-modele-donnees.md §8).
/// </summary>
public sealed class WorldVendorState
{
	public string Id { get; set; } = "";
	public List<WorldVendorStockState> Stock { get; set; } = new();
}
