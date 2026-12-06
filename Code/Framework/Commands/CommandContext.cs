#nullable enable

using System;
using Nexus.Accounts;

namespace Nexus.Commands;

/// <summary>
/// What a command handler receives: the caller and the already validated argument values.
/// </summary>
public sealed class CommandContext
{
	readonly Dictionary<string, object> values;

	public PlayerContext Caller { get; }
	public CommandDefinition Command { get; }

	public CommandContext( PlayerContext caller, CommandDefinition command, Dictionary<string, object> values )
	{
		Caller = caller;
		Command = command;
		this.values = values;
	}

	/// <summary>
	/// False when an optional argument was left out.
	/// </summary>
	public bool Has( string name ) => values.ContainsKey( name );

	public AccountSession GetPlayer( string name ) => Get<AccountSession>( name );
	public int GetInt( string name ) => Get<int>( name );
	public string GetText( string name ) => Get<string>( name );

	/// <summary>
	/// A <see cref="CommandArgumentType.Duration"/> argument: null means permanent.
	/// </summary>
	public TimeSpan? GetDuration( string name )
	{
		var value = Get<TimeSpan>( name );
		return value == TimeSpan.Zero ? null : value;
	}

	T Get<T>( string name )
	{
		if ( values.TryGetValue( name, out var value ) && value is T typed )
			return typed;

		throw new InvalidOperationException( $"Command /{Command.Name} has no {typeof( T ).Name} argument '{name}'" );
	}
}
