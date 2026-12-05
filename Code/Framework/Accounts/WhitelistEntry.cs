#nullable enable

using System;

namespace Nexus.Accounts;

/// <summary>
/// Permission for an account to create characters in a whitelisted faction.
/// </summary>
public sealed class WhitelistEntry
{
	/// <summary>
	/// Stable faction ID, e.g. <c>hl2.cp</c>.
	/// </summary>
	public string Faction { get; set; } = "";
	public ulong GrantedBy { get; set; }
	public DateTime GrantedAt { get; set; }
	public string? Note { get; set; }
}
