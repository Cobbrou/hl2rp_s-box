#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Characters;
using Nexus.Player;

namespace Nexus.Commands;

/// <summary>
/// Player commands about their own characters. Registered by <see cref="NexusServer"/>.
/// </summary>
public static class CharacterCommands
{
	/// <summary>
	/// Length of the description excerpt that stands for a stranger's name in messages.
	/// </summary>
	public const int StrangerExcerptLength = 48;

	public static void Register( CommandRegistry registry, CharacterService characters, RecognitionService recognition, PawnService pawns )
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

				if ( ctx.Caller.Server.Deaths?.IsDead( ctx.Caller.Connection ) == true )
					return CommandResult.Fail( "err.death.wait_respawn" );

				_ = BackToMenu( characters, ctx.Caller );
				return CommandResult.Success();
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "introduce",
			Aliases = new[] { "intro" },
			Arguments = new[] { new CommandArgument( "name", CommandArgumentType.Text, IsOptional: true ) },
			HelpKey = "cmd.introduce.help",
			Handler = ctx =>
			{
				var me = ctx.Caller.Character;
				if ( me is null )
					return CommandResult.Fail( "err.command.no_character" );

				var mine = pawns.Get( ctx.Caller.Connection );
				if ( mine is null )
					return CommandResult.Fail( "err.command.no_pawn" );

				// The host picks the target from replicated positions and view angles, never from the client.
				var looked = PawnLook.Find( mine.Scene, mine, characters.Rules.IntroduceRange );
				var targetConnection = looked?.Network.Owner;
				var target = targetConnection is null ? null : characters.GetActive( targetConnection );
				if ( targetConnection is null || target is null )
					return CommandResult.Fail( "err.introduce.no_target" );

				// A false name is allowed on purpose (docs/04-mecaniques.md §1.4), but it must look like a name.
				var name = ctx.Has( "name" ) ? CharacterValidator.NormalizeName( ctx.GetText( "name" ) ) : characters.DisplayName( me );
				if ( ctx.Has( "name" ) )
				{
					var error = CharacterValidator.CheckName( name, characters.Rules );
					if ( error is not null )
						return CommandResult.Fail( error, CharacterValidator.LimitArgs( characters.Rules ) );
				}

				recognition.Introduce( me, target, targetConnection.Id, name );
				ctx.Caller.Server.Notify( targetConnection, "ui.recognition.introduced", new() { ["Name"] = name } );

				var known = recognition.KnownName( me, target ) ?? CharacterValidator.Excerpt( target.Description, StrangerExcerptLength );
				return CommandResult.Success( "cmd.introduce.done", new() { ["Target"] = known, ["Name"] = name } );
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
