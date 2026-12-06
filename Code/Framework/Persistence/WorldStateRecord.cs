#nullable enable

namespace Nexus.Persistence;

/// <summary>
/// Persisted per-map state (docs/06-modele-donnees.md §8): world containers, doors, persistent items,
/// vendors and schema-prefixed map variables.
/// </summary>
public sealed class WorldStateRecord
{
	public const int CurrentSchemaVersion = 1;

	public int SchemaVersion { get; set; } = CurrentSchemaVersion;
	public string Map { get; set; } = "";
	public List<WorldDoorState> Doors { get; set; } = new();
	public List<WorldContainerState> Containers { get; set; } = new();
	public List<WorldVendorState> Vendors { get; set; } = new();
	public Dictionary<string, string> Data { get; set; } = new();
}
