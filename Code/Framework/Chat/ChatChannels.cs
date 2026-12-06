namespace Nexus.Chat;

/// <summary>
/// Chatbox tabs a <see cref="ChatClass"/> can file its messages under. The schema may use its own
/// (e.g. <c>radio</c>): such messages still show in the "all" tab.
/// </summary>
public static class ChatChannels
{
	public const string InCharacter = "ic";
	public const string OutOfCharacter = "ooc";
	public const string Radio = "radio";
	public const string Staff = "staff";
}
