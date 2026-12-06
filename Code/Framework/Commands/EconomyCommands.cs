#nullable enable

using System.Threading.Tasks;
using Nexus.Characters;
using Nexus.Economy;

namespace Nexus.Commands;

/// <summary>
/// Wallet and economy commands: staff <c>/givemoney</c> (docs/08-administration.md §3),
/// player <c>/pay</c> and <c>/withdraw</c> (docs/04-mecaniques.md §5.1).
/// </summary>
public static class EconomyCommands
{
	public static void Register( CommandRegistry registry, CharacterService characters, WalletService wallet )
	{
		registry.Register( new CommandDefinition
		{
			Name = "givemoney",
			Permission = "nexus.admin.money.give",
			Arguments = new[]
			{
				new CommandArgument( "player", CommandArgumentType.Player ),
				new CommandArgument( "amount", CommandArgumentType.Integer )
			},
			HelpKey = "cmd.givemoney.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				var character = characters.GetActive( target.Connection );
				if ( character is null )
					return CommandResult.Fail( "err.command.target_no_character", new() { ["Name"] = target.Connection.Name } );

				var delta = ctx.GetInt( "amount" );
				var result = wallet.TryAdminAdjust( character, delta, ctx.Caller.Actor );
				if ( !result.Ok )
					return CommandResult.Fail( result.MessageKey ?? "err.generic", result.Args );

				if ( target.Connection != ctx.Caller.Connection && target.Connection.IsActive )
				{
					ctx.Caller.Server.Notify( target.Connection, "ui.economy.balance_updated", new Dictionary<string, string>
					{
						["Balance"] = result.Balance.ToString()
					} );
				}

				return CommandResult.Success( "cmd.givemoney.done", new Dictionary<string, string>
				{
					["Amount"] = delta.ToString( "+#;-#;0" ),
					["Name"] = character.Name,
					["Balance"] = result.Balance.ToString()
				} );
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "pay",
			Aliases = new[] { "givetokens" },
			Arguments = new[]
			{
				new CommandArgument( "amount", CommandArgumentType.Integer )
			},
			HelpKey = "cmd.pay.help",
			Handler = ctx =>
			{
				var amount = ctx.GetInt( "amount" );
				var result = wallet.TryPayLookedAt( ctx.Caller, amount );
				return result.Ok
					? CommandResult.Success( result.MessageKey, result.Args )
					: CommandResult.Fail( result.MessageKey ?? "err.generic", result.Args );
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "withdraw",
			Aliases = new[] { "taketokens" },
			Arguments = new[]
			{
				new CommandArgument( "amount", CommandArgumentType.Integer )
			},
			HelpKey = "cmd.withdraw.help",
			Handler = ctx =>
			{
				var amount = ctx.GetInt( "amount" );
				_ = RunWithdraw( ctx.Caller, wallet, amount );
				return CommandResult.Success();
			}
		} );
	}

	static async Task RunWithdraw( PlayerContext caller, WalletService wallet, int amount )
	{
		var result = await wallet.TryWithdrawToItem( caller, amount );
		if ( result.MessageKey is not null )
			caller.Notify( result.MessageKey, result.Args );
	}
}
