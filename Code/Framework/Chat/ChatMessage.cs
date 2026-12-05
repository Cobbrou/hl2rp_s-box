#nullable enable

using Nexus.Accounts;

namespace Nexus.Chat;

/// <summary>
/// A message being sent, on the host, between parsing and delivery. Passed to <see cref="ChatClass.Prepare"/>
/// and <see cref="IChatHooks.CanSendChat"/>.
/// </summary>
public sealed class ChatMessage
{
	public required PlayerContext Speaker { get; init; }
	public required ChatClass Class { get; init; }

	/// <summary>
	/// What the player typed after the command, prefix or target, cleaned up. May be changed by <see cref="ChatClass.Prepare"/>.
	/// </summary>
	public string Text { get; set; } = "";

	/// <summary>
	/// Recipient of a <see cref="ChatScope.Private"/> message.
	/// </summary>
	public AccountSession? Target { get; init; }

	/// <summary>
	/// Format arguments shared by every recipient (the name is added per recipient).
	/// </summary>
	public Dictionary<string, string> Args { get; } = new();
}
