#nullable enable

using System;

namespace Nexus.Characters;

/// <summary>
/// One line of the character menu, sent only to the account that owns the character.
/// </summary>
public sealed class CharacterSummary
{
	public Guid Id { get; set; }
	public string Name { get; set; } = "";
	public string Description { get; set; } = "";
	public string Faction { get; set; } = "";
	public string? Rank { get; set; }
	public string Model { get; set; } = "";
	public DateTime? LastPlayedAt { get; set; }
	public bool IsDeleted { get; set; }

	/// <summary>
	/// End of the grace period of a deleted character.
	/// </summary>
	public DateTime? RestorableUntil { get; set; }

	/// <summary>
	/// Localization key explaining why it can't be played, or null if it can.
	/// </summary>
	public string? LockReason { get; set; }
}
