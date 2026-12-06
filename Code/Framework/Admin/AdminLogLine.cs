using System;

namespace Nexus.Admin;

/// <summary>
/// One log entry as shown in the admin panel's log tab (a trimmed <see cref="LogEntry"/>).
/// </summary>
public sealed class AdminLogLine
{
	public DateTime At { get; set; }
	public string Type { get; set; } = "";
	public string Message { get; set; } = "";
}
