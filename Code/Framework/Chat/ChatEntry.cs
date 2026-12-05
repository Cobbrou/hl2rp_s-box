namespace Nexus.Chat;

/// <summary>
/// A received chat line, already translated, as kept by <see cref="ChatClient"/> and shown by the chatbox.
/// </summary>
public sealed class ChatEntry
{
	public int Id { get; init; }
	public string Text { get; init; } = "";
	public string Channel { get; init; } = "";
	public string ClassId { get; init; } = "";
	public string Color { get; init; } = "";

	/// <summary>
	/// Time since it arrived, for fading.
	/// </summary>
	public RealTimeSince Age { get; init; }
}
