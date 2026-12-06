#nullable enable

using System;
using System.Globalization;
using Nexus.Accounts;

namespace Nexus.Commands;

/// <summary>
/// Every command of the gamemode, framework and schema alike. Parses, checks permission and rate limit,
/// validates arguments, runs the handler and logs staff commands. Host only.
/// </summary>
public sealed class CommandRegistry
{
	const int MaxCommandsPerSecond = 5;

	readonly Dictionary<string, CommandDefinition> byName = new( StringComparer.OrdinalIgnoreCase );
	readonly List<CommandDefinition> commands = new();
	readonly AccountService accounts;
	readonly NexusLogger logger;

	/// <summary>
	/// Name of the character a session plays, so staff can target players by RP name. Set once characters exist.
	/// </summary>
	public Func<AccountSession, string?>? CharacterName { get; set; }

	public CommandRegistry( AccountService accounts, NexusLogger logger )
	{
		this.accounts = accounts;
		this.logger = logger;
	}

	public IReadOnlyList<CommandDefinition> All => commands;

	public void Register( CommandDefinition command )
	{
		var names = command.Aliases.Prepend( command.Name ).ToList();
		var taken = names.FirstOrDefault( byName.ContainsKey );
		if ( taken is not null )
			throw new InvalidOperationException( $"Command name '/{taken}' is already registered" );

		var text = command.Arguments.FirstOrDefault( a => a.Type == CommandArgumentType.Text );
		if ( text is not null && text != command.Arguments[^1] )
			throw new InvalidOperationException( $"/{command.Name}: a Text argument must be the last one" );

		foreach ( var name in names )
		{
			byName[name] = command;
		}

		commands.Add( command );
	}

	public CommandDefinition? Find( string name ) => byName.TryGetValue( name, out var command ) ? command : null;

	/// <summary>
	/// Run a command line typed by <paramref name="caller"/>, with or without the leading slash.
	/// </summary>
	public CommandResult Execute( PlayerContext caller, string line )
	{
		if ( !caller.RateLimit( "command", MaxCommandsPerSecond, 1f ) )
			return CommandResult.Fail( "err.rate_limited" );

		var tokens = CommandParser.Tokenize( line.TrimStart().TrimStart( '/' ) );
		if ( tokens.Count == 0 )
			return CommandResult.Fail( "err.command.unknown", new() { ["Name"] = "" } );

		var command = Find( tokens[0] );
		if ( command is null )
			return CommandResult.Fail( "err.command.unknown", new() { ["Name"] = tokens[0] } );

		if ( command.Permission is not null && !caller.Has( command.Permission ) )
			return CommandResult.Fail( "err.command.no_permission" );

		var parsed = ParseArguments( command, tokens.Skip( 1 ).ToList(), out var values, out var target );
		if ( parsed is not null )
			return parsed;

		CommandResult result;
		try
		{
			result = command.Handler( new CommandContext( caller, command, values ) );
		}
		catch ( Exception e )
		{
			logger.Write( "command.error", $"/{command.Name} by {caller.Connection.Name} threw: {e.Message}", caller.Actor );
			return CommandResult.Fail( "err.generic" );
		}

		if ( result.Ok && command.IsLogged )
		{
			logger.Write( "admin.command", $"{caller.Connection.Name} ran /{command.Name} {CommandParser.Join( tokens.Skip( 1 ) )}".TrimEnd(),
				caller.Actor, target is null ? null : LogActor.FromConnection( target.Connection ),
				new Dictionary<string, object?> { ["command"] = command.Name, ["args"] = tokens.Skip( 1 ).ToList(), ["role"] = caller.Role } );
		}

		return result;
	}

	/// <summary>
	/// Returns a failure to show, or null when every argument is valid.
	/// </summary>
	CommandResult? ParseArguments( CommandDefinition command, List<string> tokens, out Dictionary<string, object> values, out AccountSession? firstPlayer )
	{
		values = new Dictionary<string, object>();
		firstPlayer = null;
		var usage = new Dictionary<string, string> { ["Usage"] = command.Usage };

		for ( var i = 0; i < command.Arguments.Count; i++ )
		{
			var argument = command.Arguments[i];

			if ( argument.Type == CommandArgumentType.Text )
			{
				var rest = string.Join( " ", tokens.Skip( i ) );
				if ( rest.Length == 0 && !argument.IsOptional )
					return CommandResult.Fail( "err.command.usage", usage );
				if ( rest.Length > 0 )
					values[argument.Name] = rest;
				break;
			}

			if ( i >= tokens.Count )
			{
				if ( argument.IsOptional )
					break;
				return CommandResult.Fail( "err.command.usage", usage );
			}

			var token = tokens[i];
			switch ( argument.Type )
			{
				case CommandArgumentType.Word:
					values[argument.Name] = token;
					break;

				case CommandArgumentType.Integer:
					if ( !int.TryParse( token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number ) )
						return CommandResult.Fail( "err.command.bad_integer", new() { ["Value"] = token } );
					values[argument.Name] = number;
					break;

				case CommandArgumentType.Duration:
					if ( !DurationParser.TryParse( token, out var duration ) )
						return CommandResult.Fail( "err.command.bad_duration", new() { ["Value"] = token } );
					// Zero stands for permanent: the values dictionary can't hold a null.
					values[argument.Name] = duration ?? TimeSpan.Zero;
					break;

				case CommandArgumentType.Player:
					var matches = PlayerResolver.Find( token, accounts.Sessions, CharacterName );
					if ( matches.Count == 0 )
						return CommandResult.Fail( "err.command.player_not_found", new() { ["Query"] = token } );
					if ( matches.Count > 1 )
						return CommandResult.Fail( "err.command.player_ambiguous", new() { ["Query"] = token, ["Names"] = string.Join( ", ", matches.Select( m => m.Connection.Name ) ) } );
					values[argument.Name] = matches[0];
					firstPlayer ??= matches[0];
					break;
			}
		}

		return null;
	}
}
