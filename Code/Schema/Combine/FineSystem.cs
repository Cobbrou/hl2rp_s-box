#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Characters;
using Nexus.Commands;
using Nexus.Player;

namespace Nexus.HL2.Combine;

/// <summary>
/// Registers <c>/fine &lt;amount&gt; &lt;reason&gt;</c> (<see cref="FineService.Permission"/>): the officer fines the citizen
/// they are looking at, in person (docs/04-mecaniques.md §5). Thin adapter over <see cref="FineService"/>.
/// </summary>
public sealed class FineSystem : GameObjectSystem<FineSystem>, ICommandHooks
{
	public FineService Service { get; } = new();

	public FineSystem( Scene scene ) : base( scene )
	{
	}

	void ICommandHooks.RegisterCommands( CommandRegistry registry )
	{
		registry.Register( new CommandDefinition
		{
			Name = "fine",
			Aliases = new[] { "amende" },
			Permission = FineService.Permission,
			Logged = true,
			Arguments = new[]
			{
				new CommandArgument( "amount", CommandArgumentType.Integer ),
				new CommandArgument( "reason", CommandArgumentType.Text )
			},
			HelpKey = "cmd.fine.help",
			Handler = ctx =>
			{
				var officer = ctx.Caller;
				if ( officer.Character is null )
					return CommandResult.Fail( "err.command.no_character" );

				var server = officer.Server;
				var mine = server.Pawns?.Get( officer.Connection );
				if ( mine is null )
					return CommandResult.Fail( "err.command.no_pawn" );

				// The host picks the target from replicated positions and view angles, never from the client.
				var targetConnection = PawnLook.Find( mine.Scene, mine, RestraintService.MaxActionRange )?.Network.Owner;
				var target = targetConnection is null ? null : server.Characters?.GetActive( targetConnection );
				if ( targetConnection is null || target is null )
					return CommandResult.Fail( "err.hl2.fine.no_target" );

				var label = server.Recognition?.KnownName( officer.Character, target )
					?? CharacterValidator.Excerpt( target.Description, CharacterCommands.StrangerExcerptLength );
				_ = Issue( officer, targetConnection, target, ctx.GetInt( "amount" ), ctx.GetText( "reason" ), label );
				return CommandResult.Success();
			}
		} );
	}

	async Task Issue( PlayerContext officer, Connection targetConnection, CharacterRecord target, int amount, string reason, string label )
	{
		try
		{
			var result = await Service.Issue( officer, target, amount, reason );
			if ( !result.Ok )
			{
				if ( officer.Connection.IsActive )
					officer.Notify( result.MessageKey ?? "err.generic", result.Args );
				return;
			}

			var args = new Dictionary<string, string> { ["Name"] = label, ["Amount"] = amount.ToString(), ["Reason"] = CharacterValidator.NormalizeName( reason ) };
			if ( officer.Connection.IsActive )
				officer.Notify( "hl2.fine.issued", args );
			if ( targetConnection.IsActive )
				officer.Server.Notify( targetConnection, "hl2.fine.received", args );
		}
		catch ( Exception e )
		{
			officer.Server.Logger?.Write( "hl2.fine.error", $"Fine by {officer.Connection.Name} failed: {e.Message}", officer.Actor );
		}
	}
}
