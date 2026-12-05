namespace Nexus.UI;

/// <summary>
/// One message shown to the local player, already translated.
/// </summary>
public sealed class Notification
{
	public int Id { get; init; }
	public string Text { get; init; } = "";
	public NotificationKind Kind { get; init; }
	public RealTimeSince Age { get; init; }
}
