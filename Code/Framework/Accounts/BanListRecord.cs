namespace Nexus.Accounts;

/// <summary>
/// Persisted list of every ban issued on this server, active or not.
/// </summary>
public sealed class BanListRecord
{
	public const int CurrentSchemaVersion = 1;

	public int SchemaVersion { get; set; } = CurrentSchemaVersion;
	public List<BanRecord> Bans { get; set; } = new();
}
