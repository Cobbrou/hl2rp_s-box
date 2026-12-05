#nullable enable

using System;

namespace Nexus.Accounts;

/// <summary>
/// One ban. Bans are never deleted: lifting one sets <see cref="ExpiresAt"/> to the lift time, so history is kept.
/// </summary>
public sealed class BanRecord
{
	public Guid Id { get; set; } = Guid.NewGuid();
	public ulong SteamId { get; set; }
	public string Reason { get; set; } = "";

	/// <summary>
	/// SteamID of the staff member, or null when issued by the server console.
	/// </summary>
	public ulong? BannedBy { get; set; }

	public DateTime CreatedAt { get; set; }

	/// <summary>
	/// When the ban ends, or null for a permanent ban.
	/// </summary>
	public DateTime? ExpiresAt { get; set; }

	public bool IsActive( DateTime now ) => ExpiresAt is null || ExpiresAt > now;
}
