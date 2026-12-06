#nullable enable

using Nexus.Characters;
using Nexus.Player;

namespace Nexus.Commands;

/// <summary>
/// Staff commands of the death cycle (docs/08-administration.md §3): <c>/slay</c> and <c>/revive</c>.
/// Registered by <see cref="NexusServer"/>. <c>/pk</c> lives with the character commands.
/// </summary>
public static class DeathCommands
{
	public static void Register( CommandRegistry registry, CharacterService characters, DeathService deaths )
	{
		var player = new CommandArgument( "player", CommandArgumentType.Player );

		registry.Register( new CommandDefinition
		{
			Name = "slay",
			Permission = "nexus.admin.character.edit",
			Arguments = new[] { player },
			HelpKey = "cmd.slay.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				var targetCtx = new PlayerContext( ctx.Caller.Server, target );
				var character = characters.GetActive( target.Connection );
				if ( character is null )
					return CommandResult.Fail( "err.command.target_no_character", new() { ["Name"] = target.Connection.Name } );

				var error = deaths.Kill( targetCtx, null, "admin" );
				if ( error is not null )
					return CommandResult.Fail( error, new() { ["Name"] = target.Connection.Name } );

				ctx.Caller.Server.Logger?.Write( "admin.character.slay", $"{ctx.Caller.Connection.Name} slew {character.Name}",
					ctx.Caller.Actor, targetCtx.Actor );
				return CommandResult.Success( "cmd.slay.done", new() { ["Name"] = target.Connection.Name } );
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "revive",
			Permission = "nexus.admin.character.edit",
			Arguments = new[] { player },
			HelpKey = "cmd.revive.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				var targetCtx = new PlayerContext( ctx.Caller.Server, target );
				var character = characters.GetActive( target.Connection );
				if ( character is null )
					return CommandResult.Fail( "err.command.target_no_character", new() { ["Name"] = target.Connection.Name } );

				var error = deaths.Revive( targetCtx, ctx.Caller.Actor );
				if ( error is not null )
					return CommandResult.Fail( error, new() { ["Name"] = target.Connection.Name } );

				ctx.Caller.Server.Logger?.Write( "admin.character.revive", $"{ctx.Caller.Connection.Name} revived {character.Name}",
					ctx.Caller.Actor, targetCtx.Actor );
				return CommandResult.Success( "cmd.revive.done", new() { ["Name"] = target.Connection.Name } );
			}
		} );
	}
}
