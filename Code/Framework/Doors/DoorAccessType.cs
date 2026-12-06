#nullable enable

namespace Nexus.Doors;

/// <summary>
/// Access policy of a map door (docs/04-mecaniques.md §6, docs/06-modele-donnees.md §8).
/// </summary>
public enum DoorAccessType
{
	/// <summary>
	/// Anyone may open when unlocked; lock control requires a key, override permission or door admin permission.
	/// </summary>
	Public,

	/// <summary>
	/// Restricted to members of configured factions (plus key holders and override permissions).
	/// </summary>
	Faction,

	/// <summary>
	/// Assigned to specific character IDs (e.g. an apartment), plus key holders and override permissions (e.g. Civil Protection).
	/// </summary>
	Assigned
}
