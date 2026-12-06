#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Admin;
using Nexus.Characters;

namespace Nexus.Commands;

/// <summary>
/// Staff sanctions and log access (docs/08-administration.md §3): <c>/kick</c>, <c>/ban</c>, <c>/unban</c>, <c>/logs</c>.
/// Staff may only sanction players of a strictly lower role (<see cref="PermissionService.Outranks"/>).
/// Registered by <see cref="NexusServer"/>.
/// </summary>
public static class ModerationCommands
{
	/// <summary>
	/// Staff who see sanctions as they happen.
	/// </summary>
	const string AlertNode = AdminNet.LogsNode;

	public static void Register( CommandRegistry registry, AccountService accounts, BanService bans, PermissionService permissions, CharacterService characters )
	{
		// Opens the admin panel on its log tab; the panel then asks the host for the matching entries.
		registry.Register( new CommandDefinition
		{
			Name = "logs",
			Permission = AdminNet.LogsNode,
			Arguments = new[] { new CommandArgument( "filter", CommandArgumentType.Text, IsOptional: true ) },
			HelpKey = "cmd.logs.help",
			Handler = ctx =>
			{
				AdminNet.SendOpen( ctx.Caller, "logs", ctx.Has( "filter" ) ? ctx.GetText( "filter" ) : "" );
				return CommandResult.Success();
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "kick",
			Permission = "nexus.admin.kick",
			Arguments = new[]
			{
				new CommandArgument( "player", CommandArgumentType.Player ),
				new CommandArgument( "reason", CommandArgumentType.Text )
			},
			HelpKey = "cmd.kick.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				var reason = ctx.GetText( "reason" );
				if ( target.Connection == ctx.Caller.Connection )
					return CommandResult.Fail( "err.command.self" );
				if ( !permissions.Outranks( ctx.Caller.Role, permissions.GetRole( target ) ) )
					return CommandResult.Fail( "err.command.target_immune", new() { ["Name"] = target.Connection.Name } );

				var server = ctx.Caller.Server;
				server.Logger?.Write( "admin.kick", $"{ctx.Caller.Connection.Name} kicked {target.Connection.Name}: {reason}",
					ctx.Caller.Actor, LogActor.FromConnection( target.Connection ), new Dictionary<string, object?> { ["reason"] = reason } );

				var args = new Dictionary<string, string> { ["Name"] = target.Connection.Name, ["Staff"] = ctx.Caller.Connection.Name, ["Reason"] = reason };
				target.Connection.Kick( Language.GetPhrase( "err.connection.kicked", new Dictionary<string, object> { ["Reason"] = reason } ) );
				server.NotifyStaff( AlertNode, "ui.admin.kicked", args, except: ctx.Caller.Connection );
				return CommandResult.Success( "cmd.kick.done", args );
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "ban",
			Permission = "nexus.admin.ban",
			Arguments = new[]
			{
				new CommandArgument( "player|steamid", CommandArgumentType.Word ),
				new CommandArgument( "duration", CommandArgumentType.Duration ),
				new CommandArgument( "reason", CommandArgumentType.Text )
			},
			HelpKey = "cmd.ban.help",
			Handler = ctx =>
			{
				var query = ctx.GetText( "player|steamid" );
				var target = ResolveTarget( query, accounts, characters, out var failure );
				if ( target is null )
					return failure!;

				if ( target.Value.SteamId == ctx.Caller.Account.SteamId )
					return CommandResult.Fail( "err.command.self" );

				_ = Ban( ctx.Caller, accounts, bans, permissions, target.Value.SteamId, target.Value.Label, ctx.GetDuration( "duration" ), ctx.GetText( "reason" ) );
				return CommandResult.Success();
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "unban",
			Permission = "nexus.admin.ban",
			Arguments = new[] { new CommandArgument( "steamid", CommandArgumentType.Word ) },
			HelpKey = "cmd.unban.help",
			Handler = ctx =>
			{
				var text = ctx.GetText( "steamid" );
				if ( !ulong.TryParse( text, out var steamId ) || steamId == 0 )
					return CommandResult.Fail( "err.command.bad_steamid", new() { ["Value"] = text } );

				_ = Unban( ctx.Caller, bans, steamId );
				return CommandResult.Success();
			}
		} );
	}

	/// <summary>
	/// An online player (by any name) or, if nobody online matches, a raw SteamID. Null with a failure otherwise.
	/// </summary>
	static (ulong SteamId, string Label)? ResolveTarget( string query, AccountService accounts, CharacterService characters, out CommandResult? failure )
	{
		failure = null;
		var online = PlayerResolver.Find( query, accounts.Sessions, s => characters.GetActive( s.Connection )?.Name );
		if ( online.Count > 1 )
		{
			failure = CommandResult.Fail( "err.command.player_ambiguous", new() { ["Query"] = query, ["Names"] = string.Join( ", ", online.Select( s => s.Connection.Name ) ) } );
			return null;
		}

		if ( online.Count == 1 )
			return (online[0].Account.SteamId, online[0].Connection.Name);

		if ( ulong.TryParse( query, out var steamId ) && steamId > 0 )
			return (steamId, query);

		failure = CommandResult.Fail( "err.command.player_not_found", new() { ["Query"] = query } );
		return null;
	}

	static async Task Ban( PlayerContext caller, AccountService accounts, BanService bans, PermissionService permissions,
		ulong steamId, string label, TimeSpan? duration, string reason )
	{
		var server = caller.Server;
		try
		{
			// The target may be offline: its role comes from its stored account (a never-seen SteamID is a user).
			var account = await accounts.FindOrLoad( steamId );
			var targetRole = account is null ? RoleDefinition.User : permissions.GetStoredRole( account );
			if ( !permissions.Outranks( caller.Role, targetRole ) )
			{
				NotifyCaller( caller, "err.command.target_immune", new() { ["Name"] = label } );
				return;
			}

			var ban = await bans.Ban( steamId, reason, duration, caller.Actor );

			var shownDuration = duration is null ? "#cmd.ban.permanent" : DurationParser.Format( duration );
			var args = new Dictionary<string, string> { ["Name"] = label, ["Staff"] = caller.Connection.Name, ["Duration"] = shownDuration, ["Reason"] = reason };

			// Every connection of that SteamID: several local instances may share it.
			var kickText = ban.ExpiresAt is null
				? Language.GetPhrase( "err.connection.banned_permanent", new Dictionary<string, object> { ["Reason"] = reason } )
				: Language.GetPhrase( "err.connection.banned", new Dictionary<string, object> { ["Reason"] = reason, ["Expires"] = $"{ban.ExpiresAt:yyyy-MM-dd HH:mm} UTC" } );
			foreach ( var session in accounts.Sessions.Where( s => s.Account.SteamId == steamId ).ToList() )
			{
				if ( session.Connection.IsActive )
					session.Connection.Kick( kickText );
			}

			NotifyCaller( caller, "cmd.ban.done", args );
			server.NotifyStaff( AlertNode, "ui.admin.banned", args, except: caller.Connection );
		}
		catch ( Exception e )
		{
			server.Logger?.Write( "command.error", $"Ban of {steamId} by {caller.Connection.Name} failed: {e.Message}", caller.Actor );
			NotifyCaller( caller, "err.generic" );
		}
	}

	static async Task Unban( PlayerContext caller, BanService bans, ulong steamId )
	{
		try
		{
			var lifted = await bans.Unban( steamId, caller.Actor );
			NotifyCaller( caller, lifted ? "cmd.unban.done" : "err.ban.not_banned", new() { ["Name"] = steamId.ToString() } );
		}
		catch ( Exception e )
		{
			caller.Server.Logger?.Write( "command.error", $"Unban of {steamId} by {caller.Connection.Name} failed: {e.Message}", caller.Actor );
			NotifyCaller( caller, "err.generic" );
		}
	}

	static void NotifyCaller( PlayerContext caller, string key, Dictionary<string, string>? args = null )
	{
		if ( caller.Connection.IsActive )
			caller.Notify( key, args );
	}
}
