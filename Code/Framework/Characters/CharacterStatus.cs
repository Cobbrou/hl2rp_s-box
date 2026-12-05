namespace Nexus.Characters;

/// <summary>
/// Lifecycle of a character. A character whose faction whitelist was revoked stays <see cref="Active"/>
/// but is not playable: that is computed from the account, never stored, so it can't drift.
/// </summary>
public enum CharacterStatus
{
	Active,

	/// <summary>
	/// Permakilled by staff: kept for history, never playable again.
	/// </summary>
	Archived,

	/// <summary>
	/// Deleted by the player. Restorable during the grace period, then hidden (the file is kept).
	/// </summary>
	Deleted
}
