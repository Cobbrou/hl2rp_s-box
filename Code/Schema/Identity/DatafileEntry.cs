#nullable enable

using System;

namespace Nexus.HL2.Identity;

/// <summary>
/// One immutable log entry inside a Combine <see cref="DatafileRecord"/> (docs/06-modele-donnees.md §6).
/// Types: <c>note</c>, <c>infraction</c>, <c>loyalty</c>, <c>bol</c>, <c>anticitizen</c>, <c>ration</c>, <c>housing</c>, <c>system</c>.
/// </summary>
public sealed class DatafileEntry
{
	public Guid Id { get; set; } = Guid.NewGuid();
	public DateTime At { get; set; } = DateTime.UtcNow;
	public string Author { get; set; } = "SYSTEM";
	public string Type { get; set; } = "note";
	public string Text { get; set; } = "";
	public int? Delta { get; set; }
	public string? Reason { get; set; }
}
