#nullable enable

using System;
using Nexus.Characters;
using Nexus.Inventory;
using Nexus.Items;

namespace Nexus.Commands;

/// <summary>
/// Staff commands for items and inventories (docs/08-administration.md §3). Registered by <see cref="NexusServer"/>.
/// </summary>
public static class InventoryAdminCommands
{
	const int MaxGiveQuantity = 50;

	public static void Register( CommandRegistry registry, CharacterService characters, ItemRegistry items, InventoryService inventory )
	{
		registry.Register( new CommandDefinition
		{
			Name = "giveitem",
			Permission = "nexus.admin.item.spawn",
			Arguments = new[]
			{
				new CommandArgument( "player", CommandArgumentType.Player ),
				new CommandArgument( "item", CommandArgumentType.Word ),
				new CommandArgument( "qty", CommandArgumentType.Integer, IsOptional: true )
			},
			HelpKey = "cmd.giveitem.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				var character = characters.GetActive( target.Connection );
				if ( character is null )
					return CommandResult.Fail( "err.command.target_no_character", new() { ["Name"] = target.Connection.Name } );

				var query = ctx.GetText( "item" );
				var definition = items.Find( query, out var matches );
				if ( definition is null )
				{
					if ( matches.Count > 1 )
					{
						return CommandResult.Fail( "err.item.ambiguous", new()
						{
							["Query"] = query,
							["Items"] = string.Join( ", ", matches.Select( m => m.Id ) )
						} );
					}

					return CommandResult.Fail( "err.item.unknown", new() { ["Item"] = query } );
				}

				var qty = ctx.Has( "qty" ) ? ctx.GetInt( "qty" ) : 1;
				if ( qty < 1 || qty > MaxGiveQuantity )
					return CommandResult.Fail( "err.item.bad_quantity", new() { ["Max"] = MaxGiveQuantity.ToString() } );

				_ = RunGiveItem( ctx.Caller, target.Connection, character, definition, qty, inventory );
				return CommandResult.Success();
			}
		} );
	}

	static async System.Threading.Tasks.Task RunGiveItem(
		PlayerContext caller,
		Connection targetConnection,
		CharacterRecord targetCharacter,
		ItemDefinition definition,
		int quantity,
		InventoryService inventory )
	{
		var result = await inventory.GiveItem( targetCharacter, definition.Id, quantity, caller.Actor );
		if ( !result.Ok )
		{
			caller.Notify( result.MessageKey ?? "err.generic", result.Args );
			return;
		}

		if ( result.MessageKey is not null )
			caller.Notify( result.MessageKey, result.Args );
		else
		{
			caller.Notify( "cmd.giveitem.done", new Dictionary<string, string>
			{
				["Qty"] = quantity.ToString(),
				["Item"] = definition.DisplayName,
				["Name"] = targetCharacter.Name
			} );
		}

		if ( targetConnection != caller.Connection && targetConnection.IsActive )
		{
			caller.Server.Notify( targetConnection, "ui.inventory.received_item", new Dictionary<string, string>
			{
				["Item"] = definition.DisplayName
			} );
		}
	}
}
