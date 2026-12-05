namespace Nexus.Commands;

/// <summary>
/// One declared argument of a command. <paramref name="Name"/> is shown in usage messages and used to read the value.
/// </summary>
public sealed record CommandArgument( string Name, CommandArgumentType Type, bool IsOptional = false );
