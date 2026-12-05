#nullable enable

using System;

namespace Nexus.Accounts;

/// <summary>
/// Persisted account, keyed by SteamID (docs/06-modele-donnees.md §1). Private: never put it in a [Sync].
/// </summary>
public sealed class AccountRecord
{
	public const int CurrentSchemaVersion = 1;

	public int SchemaVersion { get; set; } = CurrentSchemaVersion;
	public ulong SteamId { get; set; }
	public DateTime FirstSeen { get; set; }
	public DateTime LastSeen { get; set; }

	/// <summary>
	/// user | moderator | admin | superadmin | owner. Turned into permission nodes by the permission system.
	/// </summary>
	public string Role { get; set; } = "user";

	public List<WhitelistEntry> Whitelists { get; set; } = new();
	public int CharacterSlots { get; set; } = 3;
	public long PlayTimeSeconds { get; set; }
	public AccountSettings Settings { get; set; } = new();
}
