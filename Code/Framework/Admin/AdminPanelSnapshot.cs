namespace Nexus.Admin;

/// <summary>
/// Content of the admin panel for one staff member: who is online and which actions they may use.
/// The flags only shape the UI; every action is checked again by the command on the host.
/// </summary>
public sealed class AdminPanelSnapshot
{
	public List<AdminPlayerRow> Players { get; set; } = new();

	public bool CanTeleport { get; set; }
	public bool CanObserve { get; set; }
	public bool CanKick { get; set; }
	public bool CanBan { get; set; }
	public bool CanEditCharacters { get; set; }
	public bool CanReadLogs { get; set; }
}
