#nullable enable

using System;

namespace Nexus.HL2.Identity;

/// <summary>
/// Lightweight summary returned in Combine Terminal search results and active BOL lists.
/// Sent strictly via targeted RPC to authorized viewers.
/// </summary>
public sealed class DatafileSummary
{
	public string Cid { get; set; } = "";
	public string CharacterName { get; set; } = "";
	public int LoyaltyPoints { get; set; }
	public string CivilStatusKey { get; set; } = "#hl2.status.citizen";
	public string CivilStatusId { get; set; } = "citizen";
	public bool IsBol { get; set; }
	public bool IsAnticitizen { get; set; }
	public int EntryCount { get; set; }
}

/// <summary>
/// Private snapshot of a single Combine datafile sent to one authorized viewer via targeted RPC.
/// </summary>
public sealed class DatafileSnapshot
{
	public string Cid { get; set; } = "";
	public string CharacterName { get; set; } = "";
	public int LoyaltyPoints { get; set; }
	public string CivilStatusKey { get; set; } = "#hl2.status.citizen";
	public string CivilStatusId { get; set; } = "citizen";
	public List<string> Flags { get; set; } = new();
	public string Housing { get; set; } = "";
	public List<DatafileEntry> Entries { get; set; } = new();

	public bool CanEdit { get; set; }
	public bool CanModifyLoyalty { get; set; }
	public bool CanManageBol { get; set; }
	public bool CanDeleteEntry { get; set; }
}
