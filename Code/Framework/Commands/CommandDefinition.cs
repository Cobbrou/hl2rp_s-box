#nullable enable

using System;

namespace Nexus.Commands;

/// <summary>
/// A command as registered in the <see cref="CommandRegistry"/> (docs/08-administration.md §3).
/// </summary>
public sealed class CommandDefinition
{
	/// <summary>
	/// Name typed after the slash, lowercase: <c>goto</c>.
	/// </summary>
	public required string Name { get; init; }

	public IReadOnlyList<string> Aliases { get; init; } = Array.Empty<string>();

	/// <summary>
	/// Permission node required to run it, or null if everyone can.
	/// </summary>
	public string? Permission { get; init; }

	public IReadOnlyList<CommandArgument> Arguments { get; init; } = Array.Empty<CommandArgument>();

	/// <summary>
	/// Localization token of the one-line help.
	/// </summary>
	public string HelpKey { get; init; } = "";

	/// <summary>
	/// Write an <c>admin.command</c> log entry on success. On by default for commands that need a permission.
	/// </summary>
	public bool? Logged { get; init; }

	public required Func<CommandContext, CommandResult> Handler { get; init; }

	public bool IsLogged => Logged ?? Permission is not null;

	/// <summary>
	/// <c>/goto &lt;player&gt;</c>, built from the declared arguments.
	/// </summary>
	public string Usage => "/" + Name + string.Concat( Arguments.Select( a => a.IsOptional ? $" [{a.Name}]" : $" <{a.Name}>" ) );
}
