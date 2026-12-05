#nullable enable

namespace Nexus.Commands;

/// <summary>
/// Outcome of a command. <see cref="MessageKey"/> (a localization token) is shown to the caller, success or not.
/// </summary>
public sealed class CommandResult
{
	public bool Ok { get; private init; }
	public string? MessageKey { get; private init; }
	public Dictionary<string, string>? Args { get; private init; }

	public static CommandResult Success( string? messageKey = null, Dictionary<string, string>? args = null ) => new()
	{
		Ok = true,
		MessageKey = messageKey,
		Args = args
	};

	public static CommandResult Fail( string errorKey, Dictionary<string, string>? args = null ) => new()
	{
		Ok = false,
		MessageKey = errorKey,
		Args = args
	};
}
