#nullable enable

using System;

namespace Nexus.HL2.Combine;

/// <summary>
/// One alert or dispatch event shown in the Civil Protection visor HUD feed.
/// </summary>
public sealed class CombineFeedEntry
{
	public string Id { get; set; } = Guid.NewGuid().ToString( "N" );
	/// <summary>
	/// <c>info</c>, <c>request</c>, <c>biosignal</c>, <c>alert</c>, or <c>tamper</c>.
	/// </summary>
	public string Kind { get; set; } = "info";
	public string Title { get; set; } = "";
	public string Detail { get; set; } = "";
	public string TimeUtc { get; set; } = "";
	public bool HasPosition { get; set; }
	public float X { get; set; }
	public float Y { get; set; }
	public float Z { get; set; }
}

/// <summary>
/// Private HUD state pushed strictly via targeted RPC to characters with <c>hl2.cp.hud</c>.
/// Never replicated via <c>[Sync]</c>.
/// </summary>
public sealed class CombineHudSnapshot
{
	public bool Enabled { get; set; }
	public string UnitName { get; set; } = "";
	public string RadioFrequency { get; set; } = "";
	public int ActiveBolCount { get; set; }
	public List<CombineUnitSnapshot> Units { get; set; } = new();
	public List<CombineFeedEntry> Feed { get; set; } = new();
}
