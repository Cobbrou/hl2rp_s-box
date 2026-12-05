#nullable enable

namespace Nexus.Characters;

/// <summary>
/// Whether the player may create a character in a faction. Display data comes from the client's own
/// <see cref="Factions.FactionRegistry"/>; only the account-specific part is sent.
/// </summary>
public sealed class FactionOption
{
	public string Id { get; set; } = "";

	/// <summary>
	/// Localization key explaining why creation is refused, or null if allowed.
	/// </summary>
	public string? DeniedReason { get; set; }
}
