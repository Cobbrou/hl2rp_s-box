#nullable enable

using System;
using System.Threading.Tasks;

namespace Nexus.Commands;

/// <summary>
/// <c>/config get [key]</c> and <c>/config set &lt;key&gt; &lt;value&gt;</c>: read or change the server
/// configuration while it runs (docs/08-administration.md §3). Registered by <see cref="NexusServer"/>.
/// </summary>
public static class ConfigCommands
{
	public const string ViewNode = "nexus.config.view";
	public const string EditNode = "nexus.config.edit";

	/// <param name="applied">Called after a successful change with its path, to refresh values derived at boot.</param>
	public static void Register( CommandRegistry registry, ServerConfig config, Action<string> applied )
	{
		var editor = new ConfigEditor( config );

		registry.Register( new CommandDefinition
		{
			Name = "config",
			Aliases = new[] { "cfg" },
			Permission = ViewNode,
			Arguments = new[]
			{
				new CommandArgument( "get|set", CommandArgumentType.Word ),
				new CommandArgument( "key", CommandArgumentType.Word, IsOptional: true ),
				new CommandArgument( "value", CommandArgumentType.Text, IsOptional: true )
			},
			HelpKey = "cmd.config.help",
			Handler = ctx =>
			{
				var action = ctx.GetText( "get|set" ).ToLowerInvariant();
				var key = ctx.Has( "key" ) ? ctx.GetText( "key" ) : "";

				if ( action == "get" )
				{
					var read = editor.Get( key );
					if ( read.Error is not null )
						return CommandResult.Fail( read.Error, new() { ["Key"] = key } );

					return CommandResult.Success( "cmd.config.value", new() { ["Key"] = read.Path.Length == 0 ? "config" : read.Path, ["Value"] = read.Value } );
				}

				if ( action != "set" || key.Length == 0 || !ctx.Has( "value" ) )
					return CommandResult.Fail( "err.command.usage", new() { ["Usage"] = "/config set <key> <value>" } );

				if ( !ctx.Caller.Has( EditNode ) )
					return CommandResult.Fail( "err.command.no_permission" );

				var change = editor.Set( key, ctx.GetText( "value" ) );
				if ( change.Error is not null )
					return CommandResult.Fail( change.Error, new() { ["Key"] = key, ["Value"] = change.Value } );

				applied( change.Path );
				var server = ctx.Caller.Server;
				server.Logger?.Write( "admin.config", $"{ctx.Caller.Connection.Name} set {change.Path}: {change.Previous} -> {change.Value}", ctx.Caller.Actor,
					payload: new Dictionary<string, object?> { ["key"] = change.Path, ["from"] = change.Previous, ["to"] = change.Value } );
				_ = Save( ctx.Caller, config );

				return CommandResult.Success( "cmd.config.set", new() { ["Key"] = change.Path, ["Value"] = change.Value, ["Previous"] = change.Previous } );
			}
		} );
	}

	static async Task Save( PlayerContext caller, ServerConfig config )
	{
		var server = caller.Server;
		try
		{
			if ( server.Persistence is not null )
				await server.Persistence.SaveConfig( config );
		}
		catch ( Exception e )
		{
			// The change still applies until restart: tell the caller it won't survive one.
			server.Logger?.Write( "config.save_failed", $"Could not save config.json: {e.Message}", caller.Actor );
			if ( caller.Connection.IsActive )
				caller.Notify( "err.config.save_failed" );
		}
	}
}
