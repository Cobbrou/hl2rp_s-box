#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Characters;

namespace Nexus.Commands;

/// <summary>
/// Player commands about their own characters. Registered by <see cref="NexusServer"/>.
/// </summary>
public static class CharacterCommands
{
	public static void Register( CommandRegistry registry, CharacterService characters )
	{
		registry.Register( new CommandDefinition
		{
			Name = "charmenu",
			Aliases = new[] { "menu" },
			HelpKey = "cmd.charmenu.help",
			Handler = ctx =>
			{
				if ( !ctx.Caller.HasCharacter )
					return CommandResult.Fail( "err.command.no_character" );

				_ = BackToMenu( characters, ctx.Caller );
				return CommandResult.Success();
			}
		} );
	}

	static async Task BackToMenu( CharacterService characters, PlayerContext ctx )
	{
		try
		{
			await characters.Unload( ctx.Session );
		}
		catch ( Exception e )
		{
			ctx.Server.Logger?.Write( "character.error", $"Back to menu failed for {ctx.Connection.Name}: {e.Message}", ctx.Actor );
		}

		if ( ctx.Connection.IsActive )
			CharacterNet.SendState( ctx );
	}
}
