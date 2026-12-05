#nullable enable

using System.Text.Json;

namespace Nexus.Chat;

/// <summary>
/// Client-side chat history and the list of commands this player may use, as sent by the host
/// (<see cref="ChatNet"/>). Read by the chatbox; added to the NexusServer object on every machine.
/// </summary>
[Title( "Chat Client" ), Category( "Nexus" ), Icon( "chat" )]
public sealed class ChatClient : Component
{
	public const int MaxLines = 200;

	/// <summary>
	/// Seconds before the command list is asked for again when the chatbox opens.
	/// </summary>
	const float CommandsRefreshSeconds = 15f;

	public static ChatClient? Current => Game.ActiveScene?.Get<ChatClient>();

	readonly List<ChatEntry> lines = new();
	int nextId;
	RealTimeSince sinceCommandsRequested = float.MaxValue;

	public IReadOnlyList<ChatEntry> Lines => lines;

	/// <summary>
	/// Bumped on every new line, for UI build hashes.
	/// </summary>
	public int Version { get; private set; }

	public IReadOnlyList<ChatCommandInfo> Commands { get; private set; } = new List<ChatCommandInfo>();

	public int CommandsVersion { get; private set; }

	/// <summary>
	/// Ask the host for the command list, unless it was asked for recently.
	/// </summary>
	public void RefreshCommands()
	{
		if ( sinceCommandsRequested < CommandsRefreshSeconds )
			return;

		sinceCommandsRequested = 0;
		ChatNet.RequestCommands();
	}

	internal void Add( string json )
	{
		ChatLine? line;
		try
		{
			line = JsonSerializer.Deserialize<ChatLine>( json );
		}
		catch ( JsonException e )
		{
			Log.Warning( $"[Nexus] Bad chat line from host: {e.Message}" );
			return;
		}

		if ( line is null )
			return;

		// Arguments are player text: never translated, unlike notification arguments.
		var data = line.Args.ToDictionary( a => a.Key, a => (object)a.Value );
		var text = Language.GetPhrase( line.FormatKey, data );

		lines.Add( new ChatEntry
		{
			Id = nextId++,
			Text = text,
			Channel = line.Channel,
			ClassId = line.ClassId,
			Color = line.Color,
			Age = 0
		} );

		while ( lines.Count > MaxLines )
			lines.RemoveAt( 0 );

		Version++;
		Log.Info( $"[Chat] {text}" );
	}

	internal void ApplyCommands( string json )
	{
		try
		{
			Commands = JsonSerializer.Deserialize<List<ChatCommandInfo>>( json ) ?? new List<ChatCommandInfo>();
			CommandsVersion++;
		}
		catch ( JsonException e )
		{
			Log.Warning( $"[Nexus] Bad command list from host: {e.Message}" );
		}
	}
}
