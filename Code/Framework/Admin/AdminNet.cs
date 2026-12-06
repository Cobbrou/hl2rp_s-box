#nullable enable

using System;
using System.Text.Json;

namespace Nexus.Admin;

/// <summary>
/// Network adapter of the admin panel (docs/08-administration.md §3, <c>F4</c>). Staff ask for the player list
/// or for logs; the host checks permission nodes and answers by targeted RPC only. Actions are not RPCs of
/// their own: the panel types commands (<c>/kick #id …</c>) so they go through the same checks and logs.
/// </summary>
public static class AdminNet
{
	public const string PanelNode = "nexus.admin.panel";
	public const string LogsNode = "nexus.admin.logs";

	const int MaxFilterLength = 128;
	const int MaxLogLines = 150;

	/// <summary>
	/// Ask for the panel content. Refused with a message when the caller lacks <see cref="PanelNode"/>.
	/// </summary>
	[Rpc.Host]
	public static void RequestSnapshot()
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.RateLimit( "admin.snapshot", 2, 1f ) )
			return;

		if ( !ctx.Has( PanelNode ) )
		{
			ctx.Notify( "err.command.no_permission" );
			return;
		}

		var json = JsonSerializer.Serialize( BuildSnapshot( ctx ) );
		using ( Rpc.FilterInclude( ctx.Connection ) )
		{
			ReceiveSnapshot( json );
		}
	}

	/// <summary>
	/// Ask for the latest log entries matching <paramref name="filter"/> (see <see cref="NexusLogger.Search"/>).
	/// </summary>
	[Rpc.Host]
	public static void RequestLogs( string filter )
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		var logger = ctx?.Server.Logger;
		if ( ctx is null || logger is null || !ctx.RateLimit( "admin.logs", 2, 1f ) )
			return;

		if ( !ctx.Has( LogsNode ) )
		{
			ctx.Notify( "err.command.no_permission" );
			return;
		}

		SendLogs( ctx, logger, filter );
	}

	/// <summary>
	/// Open the panel of one staff member on a tab (<c>/logs</c> opens the log tab with its filter). Host only.
	/// </summary>
	public static void SendOpen( PlayerContext ctx, string tab, string filter )
	{
		using ( Rpc.FilterInclude( ctx.Connection ) )
		{
			ReceiveOpen( tab, filter );
		}
	}

	static void SendLogs( PlayerContext ctx, NexusLogger logger, string? filter )
	{
		filter ??= "";
		if ( filter.Length > MaxFilterLength )
			filter = filter[..MaxFilterLength];

		var lines = logger.Search( filter, MaxLogLines )
			.Select( e => new AdminLogLine { At = e.At, Type = e.Type, Message = e.Message } )
			.ToList();

		var json = JsonSerializer.Serialize( lines );
		using ( Rpc.FilterInclude( ctx.Connection ) )
		{
			ReceiveLogs( json );
		}
	}

	static AdminPanelSnapshot BuildSnapshot( PlayerContext ctx )
	{
		var server = ctx.Server;
		var snapshot = new AdminPanelSnapshot
		{
			CanTeleport = ctx.Has( "nexus.admin.teleport" ),
			CanObserve = ctx.Has( "nexus.admin.observer" ),
			CanKick = ctx.Has( "nexus.admin.kick" ),
			CanBan = ctx.Has( "nexus.admin.ban" ),
			CanEditCharacters = ctx.Has( "nexus.admin.character.edit" ),
			CanReadLogs = ctx.Has( LogsNode )
		};

		foreach ( var session in server.Accounts?.Sessions.Where( s => s.Connection.IsActive ).ToList() ?? new() )
		{
			var character = server.Characters?.GetActive( session.Connection );
			var displayName = character is null ? "" : server.Characters!.DisplayName( character );
			var pawn = server.Pawns?.Get( session.Connection );

			snapshot.Players.Add( new AdminPlayerRow
			{
				ConnectionId = session.Connection.Id.ToString(),
				SteamId = session.Account.SteamId.ToString(),
				SteamName = session.Connection.Name,
				CharacterName = character?.Name ?? "",
				DisplayName = displayName == character?.Name ? "" : displayName,
				Faction = character is null ? "" : server.Factions?.Get( character.Faction )?.DisplayName ?? character.Faction,
				Role = server.PermissionService?.GetRole( session ) ?? RoleDefinition.User,
				PingMs = Math.Max( 0, (int)MathF.Round( session.Connection.Ping ) ),
				IsDead = pawn is not null && pawn.IsValid() && pawn.IsDead,
				IsObserver = pawn is not null && pawn.IsValid() && pawn.IsObserver
			} );
		}

		snapshot.Players.Sort( ( a, b ) => string.Compare( a.SteamName, b.SteamName, StringComparison.OrdinalIgnoreCase ) );
		return snapshot;
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveSnapshot( string json )
	{
		AdminClient.Current?.ApplySnapshot( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveLogs( string json )
	{
		AdminClient.Current?.ApplyLogs( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveOpen( string tab, string filter )
	{
		AdminClient.Current?.ApplyOpen( tab, filter );
	}
}
