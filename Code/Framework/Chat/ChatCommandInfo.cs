#nullable enable

namespace Nexus.Chat;

/// <summary>
/// A command or chat class the player may use, for chatbox autocompletion. Sent by the host, already
/// filtered by the player's permissions.
/// </summary>
public sealed class ChatCommandInfo
{
	/// <summary>
	/// What to type, slash included: <c>/y</c>, or a prefix such as <c>//</c>.
	/// </summary>
	public string Name { get; set; } = "";

	public List<string> Aliases { get; set; } = new();

	/// <summary>
	/// <c>/y &lt;text&gt;</c>.
	/// </summary>
	public string Usage { get; set; } = "";

	/// <summary>
	/// Localization token of the help line.
	/// </summary>
	public string HelpKey { get; set; } = "";

	/// <summary>
	/// Chatbox channel of a chat class, or empty for a command.
	/// </summary>
	public string Channel { get; set; } = "";
}
