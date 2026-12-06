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

		registry.Register( new CommandDefinition
		{
			Name = "introduceall",
			Aliases = new[] { "introall" },
			Arguments = new[] { new CommandArgument( "name", CommandArgumentType.Text, IsOptional: true ) },
			HelpKey = "cmd.introduceall.help",
			Handler = ctx =>
			{
				var me = ctx.Caller.Character;
				if ( me is null )
					return CommandResult.Fail( "err.command.no_character" );

				var mine = pawns.Get( ctx.Caller.Connection );
				if ( mine is null )
					return CommandResult.Fail( "err.command.no_pawn" );

				var name = ctx.Has( "name" ) ? CharacterValidator.NormalizeName( ctx.GetText( "name" ) ) : characters.DisplayName( me );
				if ( ctx.Has( "name" ) )
				{
					var error = CharacterValidator.CheckName( name, characters.Rules );
					if ( error is not null )
						return CommandResult.Fail( error, CharacterValidator.LimitArgs( characters.Rules ) );
				}

				// Everyone within speaking range, from host-side positions. Staff observers are not in the world.
				var from = mine.WorldPosition;
				var range = characters.Rules.IntroduceAllRange;
				var count = 0;
				foreach ( var (connectionId, target) in characters.Active.ToList() )
				{
					if ( connectionId == ctx.Caller.Connection.Id || target.Id == me.Id )
						continue;

					var pawn = pawns.Get( connectionId );
					if ( pawn is null || pawn.IsObserver || pawn.WorldPosition.Distance( from ) > range )
						continue;

					// Already known under this name: nothing to learn, no log line, no notification.
					if ( target.Recognized.TryGetValue( me.Id, out var known ) && known == name )
						continue;

					var targetConnection = pawn.Network.Owner;
					if ( targetConnection is null )
						continue;

					recognition.Introduce( me, target, connectionId, name );
					ctx.Caller.Server.Notify( targetConnection, "ui.recognition.introduced", new() { ["Name"] = name } );
					count++;
				}

				return count == 0
					? CommandResult.Fail( "err.introduce.nobody" )
					: CommandResult.Success( "cmd.introduceall.done", new() { ["Count"] = count.ToString(), ["Name"] = name } );
			}
		} );

		RegisterRankChange( registry, characters, recognition, pawns, "promote", promote: true );
		RegisterRankChange( registry, characters, recognition, pawns, "demote", promote: false );
	}

	/// <summary>
	/// <c>/promote [player]</c> and <c>/demote [player]</c>: in-character rank change within the authority of the caller's rank.
	/// Without a player, the target is the character the caller is looking at.
	/// </summary>
	static void RegisterRankChange( CommandRegistry registry, CharacterService characters, RecognitionService recognition, PawnService pawns, string name, bool promote )
	{
		registry.Register( new CommandDefinition
		{
			Name = name,
			Arguments = new[] { new CommandArgument( "player", CommandArgumentType.Player, IsOptional: true ) },
			HelpKey = $"cmd.{name}.help",
			Handler = ctx =>
			{
				var me = ctx.Caller.Character;
				if ( me is null )
					return CommandResult.Fail( "err.command.no_character" );

				Connection? targetConnection;
				if ( ctx.Has( "player" ) )
				{
					targetConnection = ctx.GetPlayer( "player" ).Connection;
				}
				else
				{
					var mine = pawns.Get( ctx.Caller.Connection );
					if ( mine is null )
						return CommandResult.Fail( "err.command.no_pawn" );

					// Picked on the host from replicated positions, never from the client.
					targetConnection = PawnLook.Find( mine.Scene, mine, characters.Rules.IntroduceRange )?.Network.Owner;
				}

				var target = targetConnection is null ? null : characters.GetActive( targetConnection );
				if ( targetConnection is null || target is null )
					return CommandResult.Fail( "err.promote.no_target" );

				var label = recognition.KnownName( me, target ) ?? CharacterValidator.Excerpt( target.Description, StrangerExcerptLength );
				_ = ChangeRank( characters, ctx.Caller, me, targetConnection, target, promote, label );
				return CommandResult.Success();
			}
		} );
	}

	static async Task ChangeRank( CharacterService characters, PlayerContext caller, CharacterRecord me, Connection targetConnection,
		CharacterRecord target, bool promote, string label )
	{
		CharacterResult result;
		try
		{
			result = await characters.ChangeRankInCharacter( me, target, promote, caller.Actor );
		}
		catch ( Exception e )
		{
			caller.Server.Logger?.Write( "command.error", $"Rank change by {caller.Connection.Name} failed: {e.Message}", caller.Actor );
			result = CharacterResult.Fail( "err.generic" );
		}

		var args = new Dictionary<string, string>( result.Args ?? new() ) { ["Name"] = label };
		if ( caller.Connection.IsActive && result.MessageKey is not null )
			caller.Notify( result.MessageKey, args );

		if ( !result.Ok || !targetConnection.IsActive )
			return;

		caller.Server.Notify( targetConnection, promote ? "ui.character.promoted" : "ui.character.demoted", args );
		var targetContext = caller.Server.Resolve( targetConnection );
		if ( targetContext is not null )
			CharacterNet.SendState( targetContext );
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
