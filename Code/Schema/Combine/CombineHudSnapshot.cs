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
	/// <summary>
	/// Localization key of the title (without <c>#</c>), translated on the client with <see cref="Args"/>.
	/// </summary>
	public string TitleKey { get; set; } = "";
	/// <summary>
	/// Localization key of the detail line, or empty when <see cref="Detail"/> holds player-written text.
	/// </summary>
	public string DetailKey { get; set; } = "";
	/// <summary>
	/// Raw detail text (e.g. a citizen's /request message), shown as is when <see cref="DetailKey"/> is empty.
	/// </summary>
	public string Detail { get; set; } = "";
	/// <summary>
	/// Phrase arguments. A value starting with <c>#</c> is itself a localization key.
	/// </summary>
	public Dictionary<string, string> Args { get; set; } = new();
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
