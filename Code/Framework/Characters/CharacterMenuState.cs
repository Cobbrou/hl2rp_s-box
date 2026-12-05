#nullable enable

using System;

namespace Nexus.Characters;

/// <summary>
/// Everything the character menu shows, sent by targeted RPC to one player (never [Sync]: it is private).
/// </summary>
public sealed class CharacterMenuState
{
	public List<CharacterSummary> Characters { get; set; } = new();
	public List<FactionOption> Factions { get; set; } = new();
	public int Slots { get; set; }
	public int FreeSlots { get; set; }

	/// <summary>
	/// The character being played, or null while in the menu.
	/// </summary>
	public Guid? ActiveCharacterId { get; set; }

	/// <summary>
	/// Limits, so the form can validate before sending (the host checks again).
	/// </summary>
	public CharacterSettings Rules { get; set; } = new();
}
