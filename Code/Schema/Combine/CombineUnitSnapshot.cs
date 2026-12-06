#nullable enable

using System;

namespace Nexus.HL2.Combine;

/// <summary>
/// Live status of one active Civil Protection / Combine unit shown in the Combine Terminal and CP Visor HUD.
/// Sent strictly via targeted RPC to authorized Combine units, never via <c>[Sync]</c>.
/// </summary>
public sealed class CombineUnitSnapshot
{
	public Guid ConnectionId { get; set; }
	public string UnitName { get; set; } = "";
	public string Rank { get; set; } = "";
	public string Division { get; set; } = "";
	/// <summary>
	/// <c>active</c>, <c>unconscious</c>, or <c>lost</c>.
	/// </summary>
	public string Biosignal { get; set; } = "active";
}

/// <summary>
/// Session envelope sent to one authorized unit when opening a <see cref="CombineTerminal"/>.
/// </summary>
public sealed class CombineTerminalSessionSnapshot
{
	public string TerminalId { get; set; } = "";
	public string OperatorUnit { get; set; } = "";
	public bool CanChangeAlert { get; set; }
	public List<CombineUnitSnapshot> Units { get; set; } = new();
}
