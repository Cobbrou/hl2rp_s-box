#nullable enable

using System;
using Nexus.Doors;

namespace Nexus.Persistence;

/// <summary>
/// Persisted state and access rule of one map door (docs/06-modele-donnees.md §8).
/// </summary>
public sealed class WorldDoorState
{
	public string DoorId { get; set; } = "";
	public DoorAccessType AccessType { get; set; } = DoorAccessType.Public;
	public List<string> AllowedFactions { get; set; } = new();
	public List<Guid> AssignedCharacterIds { get; set; } = new();
	public List<string> OverridePermissions { get; set; } = new();
	public string KeyGroup { get; set; } = "";
	public bool Locked { get; set; }
	public string Title { get; set; } = "";
}
