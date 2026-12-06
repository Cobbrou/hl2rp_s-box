#nullable enable

using System;
using Nexus.Accounts;

namespace Nexus.Chat;

/// <summary>
/// A kind of chat message (docs/04-mecaniques.md §2.1): how it is typed, who hears it and how it looks.
/// Registered in the <see cref="ChatRegistry"/> by the framework, or by the schema through
/// <see cref="IChatHooks.RegisterChatClasses"/>. Ranges, cooldowns and enabled state can be overridden
/// by the operator in the <c>chat</c> section of <c>config.json</c>, keyed by <see cref="Id"/>.
/// </summary>
public sealed class ChatClass
{
	/// <summary>
	/// Stable lowercase identifier, used in config overrides and log types (<c>chat.{Id}</c>).
	/// </summary>
	public required string Id { get; init; }

	/// <summary>
	/// Words typed after the slash: <c>y</c>, <c>yell</c>. The first one is shown in help and autocompletion.
	/// </summary>
	public IReadOnlyList<string> Commands { get; init; } = Array.Empty<string>();

	/// <summary>
	/// Symbols that start a message of this class without a space: <c>//</c> for OOC.
	/// </summary>
	public IReadOnlyList<string> Prefixes { get; init; } = Array.Empty<string>();

	/// <summary>
	/// Used for any line that is neither a command nor a prefix. One class at most (IC speech).
	/// </summary>
	public bool IsDefault { get; init; }

	public ChatScope Scope { get; init; } = ChatScope.Local;

	/// <summary>
	/// Default hearing distance in world units (about 40 per metre), for <see cref="ChatScope.Local"/>.
	/// </summary>
	public float Range { get; init; } = 400f;

	/// <summary>
	/// Node needed to send, or null if everyone can.
	/// </summary>
	public string? Permission { get; init; }

	/// <summary>
	/// Node needed to receive, for <see cref="ChatScope.Permission"/>.
	/// </summary>
	public string? ListenPermission { get; init; }

	/// <summary>
	/// The speaker must be playing a character (and have a pawn, for local classes).
	/// </summary>
	public bool RequiresCharacter { get; init; }

	/// <summary>
	/// Show the speaker under the name each listener knows them by (recognition), or a description excerpt.
	/// False shows the Steam name: out-of-character classes never reveal character names.
	/// </summary>
	public bool UsesRecognition { get; init; }

	/// <summary>
	/// Tab of the chatbox (<see cref="ChatChannels"/>).
	/// </summary>
	public string Channel { get; init; } = ChatChannels.InCharacter;

	/// <summary>
	/// Localization token of a received line. Arguments: <c>{Name}</c>, <c>{Text}</c>, plus whatever
	/// <see cref="Prepare"/> adds, and <c>{Target}</c> for private messages.
	/// </summary>
	public required string FormatKey { get; init; }

	/// <summary>
	/// Localization token of the speaker's own copy, if it must read differently (private messages).
	/// </summary>
	public string? SenderFormatKey { get; init; }

	/// <summary>
	/// Localization token of the one-line help shown in autocompletion.
	/// </summary>
	public string HelpKey { get; init; } = "";

	/// <summary>
	/// Arguments shown after the command in help: <c>&lt;text&gt;</c>.
	/// </summary>
	public string ArgumentsHint { get; init; } = "<text>";

	/// <summary>
	/// Text colour, as a hex string. Never the only cue: formats carry a prefix too (docs/07-ui-ux.md §4).
	/// </summary>
	public string Color { get; init; } = "#e8e4d8";

	/// <summary>
	/// Default seconds a player must wait between two messages of this class. 0 = none.
	/// </summary>
	public float CooldownSeconds { get; init; }

	/// <summary>
	/// The message may have no text (e.g. <c>/roll</c>).
	/// </summary>
	public bool AllowEmptyText { get; init; }

	/// <summary>
	/// Host-side step run once per message, before recipients are computed: validate the text, compute values
	/// shared by every recipient (a dice result) and add them to <see cref="ChatMessage.Args"/>.
	/// Return an error localization key to refuse, or null.
	/// </summary>
	public Func<ChatMessage, string?>? Prepare { get; init; }

	/// <summary>
	/// Host-side recipient selector for <see cref="ChatScope.Custom"/> classes (e.g. radio frequencies, dispatch relays).
	/// </summary>
	public Func<ChatMessage, IReadOnlyList<AccountSession>, List<AccountSession>>? ResolveRecipients { get; init; }

	/// <summary>
	/// Optional host-side callback fired after delivery (e.g. to play audio cues or push HUD alerts).
	/// </summary>
	public Action<ChatMessage, IReadOnlyList<AccountSession>>? OnSent { get; init; }

	/// <summary>
	/// <c>/y &lt;text&gt;</c>, or the prefix when the class has no command.
	/// </summary>
	public string Usage()
	{
		var head = Commands.Count > 0 ? "/" + Commands[0] : Prefixes.FirstOrDefault() ?? "";
		return string.IsNullOrEmpty( ArgumentsHint ) ? head : $"{head} {ArgumentsHint}";
	}
}
