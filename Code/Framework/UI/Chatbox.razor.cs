#nullable enable

using System;
using Nexus.Characters;
using Nexus.Chat;
using Sandbox.UI;

namespace Nexus.UI;

/// <summary>
/// The chat (docs/07-ui-ux.md §1): recent lines in the corner, a text box opened with the chat key (IC) or
/// the OOC key, tabs per channel, input history (up/down arrows) and autocompletion of the commands this
/// player may use. Sends what is typed through <see cref="ChatNet"/>; the host decides who reads it.
/// </summary>
[Title( "Chatbox" ), Category( "Nexus" ), Icon( "forum" )]
public sealed partial class Chatbox
{
	/// <summary>
	/// Input action that opens the chat on the IC channel (Enter by default).
	/// </summary>
	public const string ChatAction = "Chat";

	/// <summary>
	/// Input action that opens the chat with the OOC prefix typed in (U by default).
	/// </summary>
	public const string OocAction = "ChatOoc";

	const string AllTab = "all";
	const float FadeSeconds = 12f;
	const int MaxShownOpen = 100;
	const int MaxShownClosed = 8;
	const int MaxSuggestions = 8;

	/// <summary>
	/// Generous client-side cap; the host enforces the configured limit.
	/// </summary>
	const int MaxInputLength = 512;

	public bool IsOpen { get; private set; }
	public static bool IsAnyOpen => Game.ActiveScene?.Get<Chatbox>()?.IsOpen ?? false;
	string Tab { get; set; } = AllTab;

	TextEntry? Entry { get; set; }
	Panel? MessageList { get; set; }

	bool wantsFocus;
	RealTimeSince sinceClosed = float.MaxValue;
	RealTimeSince sinceFocused;
	string pendingText = "";
	int lastVersion = -1;

	ChatClient? Client => ChatClient.Current;

	/// <summary>
	/// Hidden in the character menu, which takes the whole screen.
	/// </summary>
	bool Visible => CharacterClient.Current is { InMenu: false };
	int FontSize => UiPreferences.Current?.ChatFontSize ?? 15;
	bool HighContrast => UiPreferences.Current?.HighContrast ?? false;

	IEnumerable<string> Tabs
	{
		get
		{
			yield return AllTab;
			yield return ChatChannels.InCharacter;
			yield return ChatChannels.OutOfCharacter;

			if ( (Client?.Commands.Any( c => c.Channel == ChatChannels.Radio ) ?? false)
				|| (Client?.Lines.Any( l => l.Channel == ChatChannels.Radio ) ?? false) )
				yield return ChatChannels.Radio;

			// The host only lists the staff class to players allowed to use it.
			if ( Client?.Commands.Any( c => c.Channel == ChatChannels.Staff ) ?? false )
				yield return ChatChannels.Staff;
		}
	}

	IEnumerable<ChatEntry> Shown
	{
		get
		{
			if ( Client is null )
				return Enumerable.Empty<ChatEntry>();

			if ( !IsOpen )
				return Client.Lines.Where( l => l.Age < FadeSeconds + 1f ).TakeLast( MaxShownClosed );

			return Client.Lines.Where( l => Tab == AllTab || l.Channel == Tab ).TakeLast( MaxShownOpen );
		}
	}

	protected override void OnUpdate()
	{
		if ( !Visible )
		{
			if ( IsOpen )
				Close();
			return;
		}

		// The Enter that submitted a message must not reopen the box on the same press.
		if ( !IsOpen )
		{
			if ( sinceClosed > 0.2f && Input.Pressed( ChatAction ) )
				Open( "" );
			else if ( sinceClosed > 0.2f && Input.Pressed( OocAction ) )
				Open( "// " );
		}
		else
		{
			if ( Input.EscapePressed )
			{
				// Don't let the pause menu open as well.
				Input.EscapePressed = false;
				Close();
			}

			FocusEntry();

			if ( Entry is not null && Entry.HasFocus )
				sinceFocused = 0;

			// Clicked elsewhere: the box lost focus. A short grace lets a submit, which blurs first, arrive.
			if ( IsOpen && !wantsFocus && sinceFocused > 0.25f )
				Close();
		}

		var version = Client?.Version ?? -1;
		if ( version != lastVersion )
		{
			lastVersion = version;
			MessageList?.TryScrollToBottom();
		}
	}

	void Open( string text )
	{
		IsOpen = true;
		wantsFocus = true;
		sinceFocused = 0;
		pendingText = text;
		Client?.RefreshCommands();
	}

	void Close()
	{
		IsOpen = false;
		wantsFocus = false;
		sinceClosed = 0;
		Entry?.Blur();
	}

	/// <summary>
	/// The text box is created on the frame after opening and accepts focus a frame later.
	/// </summary>
	void FocusEntry()
	{
		if ( !wantsFocus || Entry is null )
			return;

		Entry.AutoComplete ??= Suggest;

		if ( pendingText.Length > 0 )
		{
			Entry.Text = pendingText;
			pendingText = "";
		}

		Entry.Focus();
		if ( Entry.HasFocus )
		{
			Entry.CaretPosition = Entry.TextLength;
			wantsFocus = false;
		}
	}

	void Submit()
	{
		var text = Entry?.Text?.Trim() ?? "";
		if ( Entry is not null )
		{
			Entry.Text = "";
			if ( text.Length > 0 )
				Entry.AddToHistory( text );
		}

		if ( text.Length > 0 )
			ChatNet.RequestSay( text );

		Close();
	}

	/// <summary>
	/// Commands starting with what was typed, while the first word is being typed.
	/// </summary>
	object[] Suggest( string text )
	{
		if ( Client is null || !text.StartsWith( '/' ) || text.Contains( ' ' ) )
			return Array.Empty<object>();

		return Client.Commands
			.Where( c => Matches( c.Name, text ) || c.Aliases.Any( a => Matches( a, text ) ) )
			.Take( MaxSuggestions )
			.Select( c => (object)new TextEntry.AutocompleteEntry
			{
				Title = string.IsNullOrEmpty( c.HelpKey ) ? c.Usage : $"{c.Usage}  —  {Language.GetPhrase( c.HelpKey )}",
				Value = c.Name + " "
			} )
			.ToArray();
	}

	static bool Matches( string name, string typed ) => name.StartsWith( typed, StringComparison.OrdinalIgnoreCase );

	protected override int BuildHash()
	{
		var client = Client;
		var fresh = client?.Lines.Count( l => l.Age < FadeSeconds ) ?? 0;
		return HashCode.Combine( Visible, IsOpen, Tab, client?.Version ?? -1, client?.CommandsVersion ?? -1, fresh, UiPreferences.Current?.Version ?? 0 );
	}
}
