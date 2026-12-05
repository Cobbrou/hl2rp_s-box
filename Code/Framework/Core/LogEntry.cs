#nullable enable

using System;

namespace Nexus;

/// <summary>
/// One structured log line (docs/06-modele-donnees.md §9). Types are dotted: <c>account.login</c>, <c>admin.ban</c>…
/// </summary>
public sealed class LogEntry
{
	public DateTime At { get; set; }
	public string Type { get; set; } = "";
	public string Message { get; set; } = "";
	public LogActor? Actor { get; set; }
	public LogActor? Target { get; set; }
	public Dictionary<string, object?>? Payload { get; set; }
}
