#nullable enable

namespace Nexus.Commands;

/// <summary>
/// Console entry point until the chat exists (M2): <c>nx goto Bob</c> runs <c>/goto Bob</c>.
/// <see cref="ConVarFlags.Server"/> makes the engine run it on the host, with the calling connection.
/// </summary>
public static class CommandConsole
{
	[ConCmd( "nx", ConVarFlags.Server, Help = "Run a Nexus command, e.g. nx goto <player>" )]
	public static void Run( Connection source, string command,
		string? a1 = null, string? a2 = null, string? a3 = null, string? a4 = null,
		string? a5 = null, string? a6 = null, string? a7 = null, string? a8 = null )
	{
		// The console has already split and unquoted the arguments: quote them again for the registry.
		var tokens = new[] { command, a1, a2, a3, a4, a5, a6, a7, a8 }.TakeWhile( t => t is not null ).Select( t => t! );
		NexusServer.Current?.ExecuteCommand( source, CommandParser.Join( tokens ) );
	}
}
