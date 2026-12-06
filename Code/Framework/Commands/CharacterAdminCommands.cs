#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Factions;

namespace Nexus.Commands;

/// <summary>
/// Staff commands about whitelists and played characters (docs/08-administration.md §3):
/// <c>/whitelist</c>, <c>/setfaction</c>, <c>/setrank</c>, <c>/setclass</c>, <c>/pk</c>, <c>/charname</c>, <c>/chardesc</c>. Registered by <see cref="NexusServer"/>.
/// </summary>
public static class CharacterAdminCommands
{
	public static void Register( CommandRegistry registry, AccountService accounts, CharacterService characters, FactionRegistry factions )
	{
		var player = new CommandArgument( "player", CommandArgumentType.Player );

		registry.Register( new CommandDefinition
		{
			Name = "whitelist",
			Aliases = new[] { "wl" },
			Permission = "nexus.admin.whitelist",
			Arguments = new[]
			{
				new CommandArgument( "add|remove", CommandArgumentType.Word ),
				new CommandArgument( "player|steamid", CommandArgumentType.Word ),
				new CommandArgument( "faction", CommandArgumentType.Word ),
				new CommandArgument( "note", CommandArgumentType.Text, IsOptional: true )
			},
			HelpKey = "cmd.whitelist.help",
			Handler = ctx =>
			{
				var action = ctx.GetText( "add|remove" ).ToLowerInvariant();
				if ( action is not ("add" or "remove") )
					return CommandResult.Fail( "err.command.usage", new() { ["Usage"] = ctx.Command.Usage } );

				var faction = FindFaction( factions, ctx.GetText( "faction" ) );
				if ( faction is null )
					return UnknownFaction( factions, ctx.GetText( "faction" ) );
				if ( !faction.RequiresWhitelist )
					return CommandResult.Fail( "err.whitelist.not_required", new() { ["Faction"] = faction.DisplayName } );

				// The target may be offline: a SteamID that matches nobody online is used as is.
				var query = ctx.GetText( "player|steamid" );
				var online = PlayerResolver.Find( query, accounts.Sessions, s => characters.GetActive( s.Connection )?.Name );
				if ( online.Count > 1 )
					return CommandResult.Fail( "err.command.player_ambiguous", new() { ["Query"] = query, ["Names"] = string.Join( ", ", online.Select( s => s.Connection.Name ) ) } );

				ulong steamId;
				string label;
				if ( online.Count == 1 )
				{
					steamId = online[0].Account.SteamId;
					label = online[0].Connection.Name;
				}
				else if ( ulong.TryParse( query, out steamId ) && steamId > 0 )
				{
					label = query;
				}
				else
				{
					return CommandResult.Fail( "err.command.player_not_found", new() { ["Query"] = query } );
				}

				var note = ctx.Has( "note" ) ? ctx.GetText( "note" ) : null;
				_ = ChangeWhitelist( ctx.Caller, accounts, characters, steamId, label, faction, action == "add", note );
				return CommandResult.Success();
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "setfaction",
			Permission = "nexus.admin.character.faction",
			Arguments = new[] { player, new CommandArgument( "faction", CommandArgumentType.Word ) },
			HelpKey = "cmd.setfaction.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				if ( characters.GetActive( target.Connection ) is null )
					return CommandResult.Fail( "err.command.target_no_character", new() { ["Name"] = target.Connection.Name } );

				var faction = FindFaction( factions, ctx.GetText( "faction" ) );
				if ( faction is null )
					return UnknownFaction( factions, ctx.GetText( "faction" ) );

				var caller = ctx.Caller;
				_ = Apply( caller, target, () => characters.SetFaction( target, faction, caller.Actor ), "ui.character.faction_changed" );
				return CommandResult.Success();
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "setrank",
			Permission = "nexus.admin.character.rank",
			Arguments = new[] { player, new CommandArgument( "rank", CommandArgumentType.Word ) },
			HelpKey = "cmd.setrank.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				var character = characters.GetActive( target.Connection );
				if ( character is null )
					return CommandResult.Fail( "err.command.target_no_character", new() { ["Name"] = target.Connection.Name } );

				var caller = ctx.Caller;
				var rank = ctx.GetText( "rank" );
				_ = Apply( caller, target, () => characters.SetRank( character, rank, caller.Actor ), "ui.character.rank_changed" );
				return CommandResult.Success();
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "setclass",
			Permission = "nexus.admin.character.class",
			Arguments = new[] { player, new CommandArgument( "class|none", CommandArgumentType.Word ) },
			HelpKey = "cmd.setclass.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				var character = characters.GetActive( target.Connection );
				if ( character is null )
					return CommandResult.Fail( "err.command.target_no_character", new() { ["Name"] = target.Connection.Name } );

				var caller = ctx.Caller;
				var value = ctx.GetText( "class|none" );
				var classId = string.Equals( value, "none", StringComparison.OrdinalIgnoreCase ) ? null : value;
				_ = Apply( caller, target, () => characters.SetClass( character, classId, caller.Actor ), "ui.character.class_changed" );
				return CommandResult.Success();
			}
		} );

		RegisterPermakill( registry, characters, player );
		RegisterCorrections( registry, characters, player );
	}

	/// <summary>
	/// <c>/charname</c> and <c>/chardesc</c>: fix the name or description of the character a player is playing.
	/// </summary>
	static void RegisterCorrections( CommandRegistry registry, CharacterService characters, CommandArgument player )
	{
		registry.Register( new CommandDefinition
		{
			Name = "charname",
			Permission = "nexus.admin.character.name",
			Arguments = new[] { player, new CommandArgument( "name", CommandArgumentType.Text ) },
			HelpKey = "cmd.charname.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				var character = characters.GetActive( target.Connection );
				if ( character is null )
					return CommandResult.Fail( "err.command.target_no_character", new() { ["Name"] = target.Connection.Name } );

				var caller = ctx.Caller;
				var name = ctx.GetText( "name" );
				_ = Apply( caller, target, () => characters.Rename( character, name, caller.Actor ), "ui.character.renamed" );
				return CommandResult.Success();
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "chardesc",
			Permission = "nexus.admin.character.description",
			Arguments = new[] { player, new CommandArgument( "description", CommandArgumentType.Text ) },
			HelpKey = "cmd.chardesc.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				var character = characters.GetActive( target.Connection );
				if ( character is null )
					return CommandResult.Fail( "err.command.target_no_character", new() { ["Name"] = target.Connection.Name } );

				var caller = ctx.Caller;
				var description = ctx.GetText( "description" );
				_ = Apply( caller, target, () => characters.SetDescription( character, description, caller.Actor ), "ui.character.description_changed" );
				return CommandResult.Success();
			}
		} );
	}

	static void RegisterPermakill( CommandRegistry registry, CharacterService characters, CommandArgument player )
	{
		registry.Register( new CommandDefinition
		{
			Name = "pk",
			Aliases = new[] { "permakill" },
			Permission = "nexus.admin.character.pk",
			Arguments = new[] { player, new CommandArgument( "reason", CommandArgumentType.Text ) },
			HelpKey = "cmd.pk.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				if ( characters.GetActive( target.Connection ) is null )
					return CommandResult.Fail( "err.command.target_no_character", new() { ["Name"] = target.Connection.Name } );

				var caller = ctx.Caller;
				var reason = ctx.GetText( "reason" );
				_ = Apply( caller, target, () => characters.Archive( target, reason, caller.Actor ), "ui.character.permakilled" );
				return CommandResult.Success();
			}
		} );
	}

	/// <summary>
	/// A faction by full ID (<c>hl2.cp</c>) or, if unambiguous, by its local part (<c>cp</c>).
	/// </summary>
	static FactionDefinition? FindFaction( FactionRegistry factions, string query )
	{
		var exact = factions.Get( query );
		if ( exact is not null )
			return exact;

		var bySuffix = factions.All.Where( f => f.Id.EndsWith( "." + query, StringComparison.OrdinalIgnoreCase ) ).ToList();
		return bySuffix.Count == 1 ? bySuffix[0] : null;
	}

	static CommandResult UnknownFaction( FactionRegistry factions, string query )
	{
		return CommandResult.Fail( "err.command.unknown_faction", new() { ["Value"] = query, ["Values"] = string.Join( ", ", factions.All.Select( f => f.Id ) ) } );
	}

	/// <summary>
	/// Run a character change, then tell the caller how it went and the target what changed.
	/// </summary>
	static async Task Apply( PlayerContext caller, AccountSession target, Func<Task<CharacterResult>> change, string targetKey )
	{
		CharacterResult result;
		try
		{
			result = await change();
		}
		catch ( Exception e )
		{
			caller.Server.Logger?.Write( "command.error", $"Character change by {caller.Connection.Name} failed: {e.Message}", caller.Actor );
			result = CharacterResult.Fail( "err.generic" );
		}

		if ( caller.Connection.IsActive && result.MessageKey is not null )
			caller.Notify( result.MessageKey, result.Args );

		if ( !result.Ok || !target.Connection.IsActive )
			return;

		var targetContext = new PlayerContext( caller.Server, target );
		if ( target.Connection != caller.Connection )
			targetContext.Notify( targetKey, result.Args );
		CharacterNet.SendState( targetContext );
	}

	static async Task ChangeWhitelist( PlayerContext caller, AccountService accounts, CharacterService characters,
		ulong steamId, string label, FactionDefinition faction, bool grant, string? note )
	{
		var args = new Dictionary<string, string> { ["Name"] = label, ["Faction"] = faction.DisplayName };

		WhitelistChange change;
		try
		{
			change = await accounts.SetWhitelist( steamId, faction.Id, grant, caller.Actor, note );
		}
		catch ( Exception e )
		{
			caller.Server.Logger?.Write( "command.error", $"Whitelist change by {caller.Connection.Name} failed: {e.Message}", caller.Actor );
			change = WhitelistChange.Failed;
		}

		var key = change switch
		{
			WhitelistChange.Granted => "cmd.whitelist.granted",
			WhitelistChange.Revoked => "cmd.whitelist.revoked",
			WhitelistChange.AlreadyGranted => "err.whitelist.already_granted",
			WhitelistChange.NotGranted => "err.whitelist.not_granted",
			WhitelistChange.AccountNotFound => "err.whitelist.account_not_found",
			_ => "err.generic"
		};

		if ( caller.Connection.IsActive )
			caller.Notify( key, args );

		if ( change is not (WhitelistChange.Granted or WhitelistChange.Revoked) )
			return;

		// Every online session of that account: a revoke locks its characters of that faction, so leave them.
		var sessions = accounts.Sessions.Where( s => s.Account.SteamId == steamId ).ToList();
		var kicked = change == WhitelistChange.Revoked ? await characters.EnforcePlayable( sessions ) : new List<AccountSession>();

		foreach ( var session in sessions.Where( s => s.Connection.IsActive ) )
		{
			var target = new PlayerContext( caller.Server, session );
			target.Notify( grant ? "ui.whitelist.granted" : "ui.whitelist.revoked", args );
			if ( kicked.Contains( session ) )
				target.Notify( "err.character.locked" );
			CharacterNet.SendState( target );
		}
	}
}
