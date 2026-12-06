namespace Nexus.Admin;

/// <summary>
/// One connected player as staff see it in the admin panel. Sent only to staff holding
/// <see cref="AdminNet.PanelNode"/>: it carries the character's real name.
/// </summary>
public sealed class AdminPlayerRow
{
	/// <summary>
	/// Connection ID, used as <c>#id</c> target in commands: unique even when local instances share a SteamID.
	/// </summary>
	public string ConnectionId { get; set; } = "";
	public string SteamId { get; set; } = "";
	public string SteamName { get; set; } = "";

	/// <summary>
	/// Real character name, or empty while in the character menu.
	/// </summary>
	public string CharacterName { get; set; } = "";

	/// <summary>
	/// Name shown in game when it differs from the real one (a Combine unit name), or empty.
	/// </summary>
	public string DisplayName { get; set; } = "";

	/// <summary>
	/// Faction display token (<c>#faction.cp.name</c>), or empty.
	/// </summary>
	public string Faction { get; set; } = "";

	public string Role { get; set; } = "";
	public int PingMs { get; set; }
	public bool IsDead { get; set; }
	public bool IsObserver { get; set; }
}
