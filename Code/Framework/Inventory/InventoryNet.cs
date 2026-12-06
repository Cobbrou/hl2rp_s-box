#nullable enable

using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace Nexus.Inventory;

/// <summary>
/// Network adapter of the inventory system (docs/05-architecture.md §3, docs/11-conventions.md §3).
/// Clients request operations via <c>[Rpc.Host]</c>; the host resolves, rate-limits, delegates to
/// <see cref="InventoryService"/> and replicates snapshots strictly by targeted RPC (never <c>[Sync]</c>).
/// </summary>
public static class InventoryNet
{
	public static void SendSnapshot( Connection connection, InventorySnapshot snapshot )
	{
		if ( !connection.IsActive )
			return;

		var json = JsonSerializer.Serialize( snapshot );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveSnapshot( json );
		}
	}

	public static void SendCloseSecondary( Connection connection )
	{
		if ( !connection.IsActive )
			return;

		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveCloseSecondary();
		}
	}

	public static void SendClear( Connection connection )
	{
		if ( !connection.IsActive )
			return;

		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveClear();
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveSnapshot( string json )
	{
		InventoryClient.Current?.ApplySnapshot( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveCloseSecondary()
	{
		InventoryClient.Current?.ApplyCloseSecondary();
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveClear()
	{
		InventoryClient.Current?.ApplyClear();
	}

	[Rpc.Host]
	public static void RequestRefresh()
	{
		var ctx = Begin( 4, 1f, requireFreeHands: false );
		if ( ctx is not null )
			ctx.Server.Inventory!.RefreshPlayer( ctx.Connection );
	}

	[Rpc.Host]
	public static void RequestMove( string fromInvId, string itemId, string toInvId, int targetX, int targetY )
	{
		var ctx = Begin( 10, 1f );
		if ( ctx is null )
			return;

		if ( !Guid.TryParse( fromInvId, out var from ) || !Guid.TryParse( itemId, out var item ) || !Guid.TryParse( toInvId, out var to ) )
			return;

		var result = ctx.Server.Inventory!.TryMove( ctx, from, item, to, targetX, targetY );
		if ( !result.Ok && result.MessageKey is not null )
			ctx.Notify( result.MessageKey, result.Args );
	}

	[Rpc.Host]
	public static void RequestAction( string invId, string itemId, string actionId )
	{
		var ctx = Begin( 10, 1f );
		if ( ctx is null )
			return;

		if ( !Guid.TryParse( invId, out var inv ) || !Guid.TryParse( itemId, out var item ) || string.IsNullOrWhiteSpace( actionId ) )
			return;

		var result = ctx.Server.Inventory!.TryExecuteAction( ctx, inv, item, actionId );
		if ( result.MessageKey is not null )
			ctx.Notify( result.MessageKey, result.Args );
	}

	[Rpc.Host]
	public static void RequestGive( string invId, string itemId )
	{
		var ctx = Begin( 5, 1f );
		if ( ctx is null )
			return;

		if ( !Guid.TryParse( invId, out var inv ) || !Guid.TryParse( itemId, out var item ) )
			return;

		_ = RunGive( ctx, inv, item );
	}

	[Rpc.Host]
	public static void RequestDrop( string invId, string itemId )
	{
		var ctx = Begin( 5, 1f );
		if ( ctx is null )
			return;

		if ( !Guid.TryParse( invId, out var inv ) || !Guid.TryParse( itemId, out var item ) )
			return;

		var handler = ctx.Server.Inventory!.HandleDrop;
		if ( handler is null )
		{
			ctx.Notify( "err.inventory.drop_unavailable" );
			return;
		}

		var result = handler( ctx, inv, item );
		if ( result.MessageKey is not null )
			ctx.Notify( result.MessageKey, result.Args );
	}

	[Rpc.Host]
	public static void RequestCloseSecondary()
	{
		var ctx = Begin( 10, 1f, requireFreeHands: false );
		if ( ctx is not null )
			ctx.Server.Inventory!.CloseSecondary( ctx.Connection );
	}

	static PlayerContext? Begin( int max, float perSeconds, bool requireFreeHands = true )
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.Inventory is null )
			return null;

		if ( !ctx.RateLimit( "inventory", max, perSeconds ) )
			return null;

		if ( requireFreeHands && ctx.Server.IsPawnIncapacitated( ctx.Connection ) )
		{
			ctx.Notify( "err.pawn.incapacitated" );
			return null;
		}

		return ctx;
	}

	static async Task RunGive( PlayerContext ctx, Guid invId, Guid itemId )
	{
		var result = await ctx.Server.Inventory!.TryGiveToLookedAt( ctx, invId, itemId );
		if ( result.MessageKey is not null )
			ctx.Notify( result.MessageKey, result.Args );
	}
}
