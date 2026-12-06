#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Characters;
using Nexus.Doors;
using Nexus.Factions;
using Nexus.Interaction;
using Nexus.Player;

namespace Nexus.Commands;

/// <summary>
/// Commands to assign, unassign, lock, restrict and issue keys for map doors (docs/04-mecaniques.md §6).
/// </summary>
public static class DoorCommands
{
	const float CommandRange = 180f;

	public static void Register( CommandRegistry registry, CharacterService characters, FactionRegistry factions, PawnService pawns, DoorService doors )
	{
		registry.Register( new CommandDefinition
		{
			Name = "doorassign",
			Permission = "nexus.doors.assign",
			Arguments = new[]
			{
				new CommandArgument( "player", CommandArgumentType.Player )
			},
			HelpKey = "cmd.doorassign.help",
			Handler = ctx =>
			{
				var door = FindLookedAtDoor( ctx.Caller, pawns );
				if ( door is null )
					return CommandResult.Fail( "err.door.none_looked_at" );

				var target = ctx.GetPlayer( "player" );
				var character = characters.GetActive( target.Connection );
				if ( character is null )
					return CommandResult.Fail( "err.command.target_no_character", new() { ["Name"] = target.Connection.Name } );

				_ = RunAssign( ctx.Caller, target.Connection, character, door, doors );
				return CommandResult.Success();
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "doorunassign",
			Permission = "nexus.doors.assign",
			HelpKey = "cmd.doorunassign.help",
			Handler = ctx =>
			{
				var door = FindLookedAtDoor( ctx.Caller, pawns );
				if ( door is null )
					return CommandResult.Fail( "err.door.none_looked_at" );

				_ = RunUnassign( ctx.Caller, door, doors );
				return CommandResult.Success();
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "doorgivekey",
			Permission = "nexus.doors.assign",
			Arguments = new[]
			{
				new CommandArgument( "player", CommandArgumentType.Player )
			},
			HelpKey = "cmd.doorgivekey.help",
			Handler = ctx =>
			{
				var door = FindLookedAtDoor( ctx.Caller, pawns );
				if ( door is null )
					return CommandResult.Fail( "err.door.none_looked_at" );

				var target = ctx.GetPlayer( "player" );
				var character = characters.GetActive( target.Connection );
				if ( character is null )
					return CommandResult.Fail( "err.command.target_no_character", new() { ["Name"] = target.Connection.Name } );

				_ = RunGiveKey( ctx.Caller, target.Connection, character, door, doors );
				return CommandResult.Success();
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "doorfaction",
			Permission = "nexus.admin.doors",
			Arguments = new[]
			{
				new CommandArgument( "faction", CommandArgumentType.Word )
			},
			HelpKey = "cmd.doorfaction.help",
			Handler = ctx =>
			{
				var door = FindLookedAtDoor( ctx.Caller, pawns );
				if ( door is null )
					return CommandResult.Fail( "err.door.none_looked_at" );

				var query = ctx.GetText( "faction" );
				if ( string.Equals( query, "none", StringComparison.OrdinalIgnoreCase ) )
				{
					_ = RunSetFaction( ctx.Caller, door, null, null, doors );
					return CommandResult.Success();
				}

				var faction = factions.Get( query );
				if ( faction is null )
				{
					var suffixMatches = factions.All
						.Where( f => f.Id.EndsWith( $".{query}", StringComparison.OrdinalIgnoreCase ) )
						.ToList();
					if ( suffixMatches.Count == 1 )
						faction = suffixMatches[0];
				}
				if ( faction is null )
				{
					return CommandResult.Fail( "err.command.unknown_faction", new Dictionary<string, string>
					{
						["Value"] = query,
						["Values"] = string.Join( ", ", factions.All.Select( f => f.Id ) )
					} );
				}

				_ = RunSetFaction( ctx.Caller, door, faction.Id, faction.DisplayName, doors );
				return CommandResult.Success();
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "doorlock",
			Permission = "nexus.doors.assign",
			HelpKey = "cmd.doorlock.help",
			Handler = ctx =>
			{
				var door = FindLookedAtDoor( ctx.Caller, pawns );
				if ( door is null )
					return CommandResult.Fail( "err.door.none_looked_at" );

				var msg = doors.TryToggleLock( ctx.Caller, door );
				if ( msg is not null && msg.StartsWith( "err.", StringComparison.Ordinal ) )
					return CommandResult.Fail( msg );

				return CommandResult.Success( msg );
			}
		} );
	}

	static DoorComponent? FindLookedAtDoor( PlayerContext caller, PawnService pawns )
	{
		var pawn = pawns.Get( caller.Connection );
		if ( pawn is null || !pawn.IsValid() )
			return null;

		var target = InteractionTargetFinder.Find( caller.Server.Scene, pawn, CommandRange );
		return target?.GetComponent<DoorComponent>();
	}

	static async Task RunAssign( PlayerContext caller, Connection targetConn, CharacterRecord character, DoorComponent door, DoorService doors )
	{
		var (ok, err) = await doors.Assign( door, character, caller.Actor );
		if ( !ok )
		{
			caller.Notify( err ?? "err.generic" );
			return;
		}

		// Also issue a physical key if the occupant has room in inventory.
		await doors.IssueKey( door, character, caller.Actor );

		caller.Notify( "cmd.doorassign.done", new Dictionary<string, string>
		{
			["Door"] = door.GetDisplayTitle(),
			["Name"] = character.Name
		} );

		if ( targetConn != caller.Connection && targetConn.IsActive )
		{
			caller.Server.Notify( targetConn, "ui.door.assigned_to_you", new Dictionary<string, string>
			{
				["Door"] = door.GetDisplayTitle()
			} );
		}
	}

	static async Task RunUnassign( PlayerContext caller, DoorComponent door, DoorService doors )
	{
		if ( await doors.Unassign( door, caller.Actor ) )
		{
			caller.Notify( "cmd.doorunassign.done", new Dictionary<string, string>
			{
				["Door"] = door.GetDisplayTitle()
			} );
		}
	}

	static async Task RunGiveKey( PlayerContext caller, Connection targetConn, CharacterRecord character, DoorComponent door, DoorService doors )
	{
		var res = await doors.IssueKey( door, character, caller.Actor );
		if ( !res.Ok )
		{
			caller.Notify( res.MessageKey ?? "err.generic", res.Args );
			return;
		}

		caller.Notify( "cmd.doorgivekey.done", new Dictionary<string, string>
		{
			["Door"] = door.GetDisplayTitle(),
			["Name"] = character.Name
		} );

		if ( targetConn != caller.Connection && targetConn.IsActive )
		{
			caller.Server.Notify( targetConn, "ui.door.key_received", new Dictionary<string, string>
			{
				["Door"] = door.GetDisplayTitle()
			} );
		}
	}

	static async Task RunSetFaction( PlayerContext caller, DoorComponent door, string? factionId, string? factionDisplay, DoorService doors )
	{
		if ( await doors.SetFaction( door, factionId, caller.Actor ) )
		{
			caller.Notify( "cmd.doorfaction.done", new Dictionary<string, string>
			{
				["Door"] = door.GetDisplayTitle(),
				["Faction"] = factionDisplay ?? "#ui.door.public"
			} );
		}
	}
}
