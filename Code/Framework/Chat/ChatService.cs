#nullable enable

using System;
using System.Globalization;
using System.Text;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Commands;
using Nexus.Player;

namespace Nexus.Chat;

/// <summary>
/// Turns a line typed in the chatbox into messages (docs/04-mecaniques.md §2): picks the chat class (or hands
/// the line to the <see cref="CommandRegistry"/>), checks permission, cooldown and hooks, computes recipients
/// from the host's view of the world, personalises the speaker's name for each recipient, delivers and logs.
/// A player never receives a message they aren't meant to hear. Host only.
/// </summary>
public sealed class ChatService
{
	/// <summary>
	/// Lets staff ignore cooldowns and disabled classes.
	/// </summary>
	public const string BypassNode = "nexus.chat.bypass";

	const int MessagesPerSecond = 2;

	readonly ChatRegistry registry;
	readonly ChatSettings settings;
	readonly AccountService accounts;
	readonly CharacterService characters;
	readonly RecognitionService recognition;
	readonly PawnService pawns;
	readonly CommandRegistry commands;
	readonly NexusLogger logger;
	readonly Func<IEnumerable<IChatHooks>> hooks;
	readonly Func<AccountSession, string, bool> hasPermission;
	readonly Action<Connection, ChatLine> deliver;
	readonly Func<double> clock;

	readonly Dictionary<(Guid Connection, string ClassId), double> lastSent = new();

	public ChatService( ChatRegistry registry, ChatSettings settings, AccountService accounts, CharacterService characters,
		RecognitionService recognition, PawnService pawns, CommandRegistry commands, NexusLogger logger,
		Func<IEnumerable<IChatHooks>> hooks, Func<AccountSession, string, bool> hasPermission,
		Action<Connection, ChatLine> deliver, Func<double> clock )
	{
		this.registry = registry;
		this.settings = settings;
		this.accounts = accounts;
		this.characters = characters;
		this.recognition = recognition;
		this.pawns = pawns;
		this.commands = commands;
		this.logger = logger;
		this.hooks = hooks;
		this.hasPermission = hasPermission;
		this.deliver = deliver;
		this.clock = clock;
	}

	public ChatRegistry Registry => registry;

	/// <summary>
	/// Hearing distance of a local class, after the operator's override.
	/// </summary>
	public float RangeOf( ChatClass chatClass ) => settings.Ranges.TryGetValue( chatClass.Id, out var range ) ? range : chatClass.Range;

	public float CooldownOf( ChatClass chatClass ) => settings.Cooldowns.TryGetValue( chatClass.Id, out var seconds ) ? seconds : chatClass.CooldownSeconds;

	public bool IsDisabled( ChatClass chatClass ) => settings.Disabled.Contains( chatClass.Id, StringComparer.OrdinalIgnoreCase );

	/// <summary>
	/// Handle a line typed by <paramref name="speaker"/>. The result's message, if any, is shown to the speaker only.
	/// </summary>
	public CommandResult Say( PlayerContext speaker, string rawLine )
	{
		var line = Clean( rawLine );
		if ( line.Length == 0 )
			return CommandResult.Success();

		if ( line.Length > settings.MaxLength )
			return CommandResult.Fail( "err.chat.too_long", new() { ["Max"] = settings.MaxLength.ToString( CultureInfo.InvariantCulture ) } );

		ChatClass? chatClass;
		string text;
		if ( registry.FindPrefix( line ) is { } prefixed )
		{
			chatClass = prefixed.Class;
			text = line[prefixed.Prefix.Length..].Trim();
		}
		else if ( line.StartsWith( '/' ) )
		{
			var (word, rest) = SplitFirstWord( line[1..] );
			chatClass = registry.FindCommand( word );

			// Not a chat class: a command typed in the chat. The registry has its own rate limit.
			if ( chatClass is null )
				return commands.Execute( speaker, line );

			text = rest;
		}
		else
		{
			chatClass = registry.Default;
			text = line;
			if ( chatClass is null )
				return CommandResult.Fail( "err.chat.unknown" );
		}

		if ( !speaker.RateLimit( "chat", MessagesPerSecond, 1f ) )
			return CommandResult.Fail( "err.rate_limited" );

		return Send( speaker, chatClass, text );
	}

	CommandResult Send( PlayerContext speaker, ChatClass chatClass, string text )
	{
		var bypass = speaker.Has( BypassNode );

		if ( IsDisabled( chatClass ) && !bypass )
			return CommandResult.Fail( "err.chat.disabled" );

		if ( chatClass.Permission is not null && !speaker.Has( chatClass.Permission ) )
			return CommandResult.Fail( "err.command.no_permission" );

		var character = speaker.Character;
		if ( chatClass.RequiresCharacter && character is null )
			return CommandResult.Fail( "err.command.no_character" );

		// The dead don't speak in character (OOC, LOOC, PM and staff stay open).
		if ( chatClass.UsesRecognition && pawns.Get( speaker.Connection ) is { IsDead: true } )
			return CommandResult.Fail( "err.death.no_speech" );

		NexusPawn? origin = null;
		if ( chatClass.Scope == ChatScope.Local )
		{
			origin = pawns.Get( speaker.Connection );
			if ( origin is null )
				return CommandResult.Fail( "err.command.no_pawn" );
		}

		AccountSession? target = null;
		if ( chatClass.Scope == ChatScope.Private )
		{
			var (query, rest) = SplitFirstWord( text );
			if ( query.Length == 0 )
				return CommandResult.Fail( "err.command.usage", new() { ["Usage"] = chatClass.Usage() } );

			// Steam name or SteamID only: matching character names would tell players who plays whom.
			var matches = PlayerResolver.Find( query, accounts.Sessions );
			if ( matches.Count == 0 )
				return CommandResult.Fail( "err.command.player_not_found", new() { ["Query"] = query } );
			if ( matches.Count > 1 )
				return CommandResult.Fail( "err.command.player_ambiguous", new() { ["Query"] = query, ["Names"] = string.Join( ", ", matches.Select( m => m.Connection.Name ) ) } );
			if ( matches[0].Connection == speaker.Connection )
				return CommandResult.Fail( "err.command.self" );

			target = matches[0];
			text = rest;
		}

		if ( text.Length == 0 && !chatClass.AllowEmptyText )
			return CommandResult.Fail( "err.command.usage", new() { ["Usage"] = chatClass.Usage() } );

		var cooldown = CooldownOf( chatClass );
		var now = clock();
		var key = (speaker.Connection.Id, chatClass.Id);
		if ( cooldown > 0 && !bypass && lastSent.TryGetValue( key, out var last ) && now - last < cooldown )
		{
			var wait = (int)Math.Ceiling( cooldown - (now - last) );
			return CommandResult.Fail( "err.chat.cooldown", new() { ["Seconds"] = wait.ToString( CultureInfo.InvariantCulture ) } );
		}

		var message = new ChatMessage { Speaker = speaker, Class = chatClass, Text = text, Target = target };

		var error = chatClass.Prepare?.Invoke( message );
		if ( error is not null )
			return CommandResult.Fail( error, new Dictionary<string, string>( message.Args ) );

		foreach ( var hook in hooks() )
		{
			error = hook.CanSendChat( message );
			if ( error is not null )
				return CommandResult.Fail( error );
		}

		var recipients = Recipients( message, origin );
		foreach ( var recipient in recipients )
		{
			deliver( recipient.Connection, BuildLine( message, recipient ) );
		}

		message.Class.OnSent?.Invoke( message, recipients );

		lastSent[key] = now;
		Log( message, character, recipients );
		return CommandResult.Success();
	}

	/// <summary>
	/// Who receives <paramref name="message"/>, the speaker included. Positions are the pawns' replicated ones.
	/// </summary>
	List<AccountSession> Recipients( ChatMessage message, NexusPawn? origin )
	{
		var speaker = message.Speaker.Session;
		var online = accounts.Sessions.Where( s => s.Connection.IsActive || s == speaker ).ToList();

		switch ( message.Class.Scope )
		{
			case ChatScope.Global:
				return online;

			case ChatScope.Private:
				return message.Target is null ? new List<AccountSession> { speaker } : new List<AccountSession> { speaker, message.Target };

			case ChatScope.Permission:
				var node = message.Class.ListenPermission!;
				return online.Where( s => s == speaker || hasPermission( s, node ) ).ToList();

			case ChatScope.Custom:
				return message.Class.ResolveRecipients?.Invoke( message, online ) ?? new List<AccountSession> { speaker };

			default:
				var range = RangeOf( message.Class );
				var from = origin!.WorldPosition;
				return online.Where( s =>
				{
					if ( s == speaker )
						return true;

					// Players in the character menu have no ears in the world.
					if ( characters.GetActive( s.Connection ) is null )
						return false;

					var pawn = pawns.Get( s.Connection );
					return pawn is not null && pawn.WorldPosition.Distance( from ) <= range;
				} ).ToList();
		}
	}

	ChatLine BuildLine( ChatMessage message, AccountSession recipient )
	{
		var isSpeaker = recipient == message.Speaker.Session;
		var args = new Dictionary<string, string>( message.Args );
		if ( !args.ContainsKey( "Name" ) )
			args["Name"] = NameFor( message, recipient );
		args["Text"] = message.Text;

		if ( message.Target is not null )
			args["Target"] = message.Target.Connection.Name;

		return new ChatLine
		{
			ClassId = message.Class.Id,
			Channel = message.Class.Channel,
			Color = message.Class.Color,
			FormatKey = isSpeaker && message.Class.SenderFormatKey is not null ? message.Class.SenderFormatKey : message.Class.FormatKey,
			Args = args
		};
	}

	/// <summary>
	/// The speaker as <paramref name="recipient"/> knows them: their own name, a recognised name, or a
	/// description excerpt. Out-of-character classes use the Steam name.
	/// </summary>
	string NameFor( ChatMessage message, AccountSession recipient )
	{
		var speaker = message.Speaker;
		var character = speaker.Character;
		if ( !message.Class.UsesRecognition || character is null )
			return speaker.Connection.Name;

		if ( recipient == speaker.Session )
			return characters.DisplayName( character );

		var viewer = characters.GetActive( recipient.Connection );
		var known = viewer is null ? null : recognition.KnownName( viewer, character );
		return known ?? CharacterValidator.Excerpt( character.Description, CharacterCommands.StrangerExcerptLength );
	}

	void Log( ChatMessage message, CharacterRecord? character, List<AccountSession> recipients )
	{
		var speaker = message.Speaker;
		var who = character is null ? speaker.Connection.Name : $"{speaker.Connection.Name} ({character.Name})";
		var extra = message.Args.Count > 0 ? " " + string.Join( " ", message.Args.Select( a => $"{a.Key}={a.Value}" ) ) : "";
		var to = message.Target is null ? "" : $" -> {message.Target.Connection.Name}";

		var payload = new Dictionary<string, object?>
		{
			["text"] = message.Text,
			["heardBy"] = recipients.Select( r => r.Account.SteamId ).ToList()
		};
		foreach ( var (name, value) in message.Args )
		{
			payload[char.ToLowerInvariant( name[0] ) + name[1..]] = value;
		}

		logger.Write( $"chat.{message.Class.Id}", $"[{message.Class.Id}] {who}{to}: {message.Text}{extra}".TrimEnd(),
			speaker.Actor, message.Target is null ? null : LogActor.FromConnection( message.Target.Connection ), payload );
	}

	/// <summary>
	/// What the player may type, for autocompletion: chat classes and commands they have permission for.
	/// </summary>
	public List<ChatCommandInfo> ListCommands( PlayerContext ctx )
	{
		var bypass = ctx.Has( BypassNode );
		var list = new List<ChatCommandInfo>();

		foreach ( var chatClass in registry.All )
		{
			if ( chatClass.Permission is not null && !ctx.Has( chatClass.Permission ) )
				continue;
			if ( IsDisabled( chatClass ) && !bypass )
				continue;

			// Enumerable.Concat is not on the sandbox whitelist (SB500).
			var names = chatClass.Commands.Select( c => "/" + c ).ToList();
			names.AddRange( chatClass.Prefixes );
			if ( names.Count == 0 )
				continue;

			list.Add( new ChatCommandInfo
			{
				Name = names[0],
				Aliases = names.Skip( 1 ).ToList(),
				Usage = chatClass.Usage(),
				HelpKey = chatClass.HelpKey,
				Channel = chatClass.Channel
			} );
		}

		foreach ( var command in commands.All )
		{
			if ( command.Permission is not null && !ctx.Has( command.Permission ) )
				continue;

			list.Add( new ChatCommandInfo
			{
				Name = "/" + command.Name,
				Aliases = command.Aliases.Select( a => "/" + a ).ToList(),
				Usage = command.Usage,
				HelpKey = command.HelpKey
			} );
		}

		return list.OrderBy( c => c.Name, StringComparer.OrdinalIgnoreCase ).ToList();
	}

	/// <summary>
	/// Drop the cooldowns of a connection, e.g. when it disconnects.
	/// </summary>
	public void Forget( Guid connectionId )
	{
		foreach ( var key in lastSent.Keys.Where( k => k.Connection == connectionId ).ToList() )
		{
			lastSent.Remove( key );
		}
	}

	/// <summary>
	/// One line, no control characters (newlines and tabs become spaces), trimmed.
	/// </summary>
	public static string Clean( string? text )
	{
		if ( string.IsNullOrEmpty( text ) )
			return "";

		var builder = new StringBuilder( text.Length );
		foreach ( var c in text )
		{
			builder.Append( char.IsControl( c ) ? ' ' : c );
		}

		return builder.ToString().Trim();
	}

	static (string Word, string Remainder) SplitFirstWord( string text )
	{
		text = text.TrimStart();
		var space = text.IndexOf( ' ' );
		return space < 0 ? (text, "") : (text[..space], text[(space + 1)..].Trim());
	}
}
