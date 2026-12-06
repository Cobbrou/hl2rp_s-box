#nullable enable

using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace Nexus.Economy;

/// <summary>
/// Network adapter for vendor trading (docs/11-conventions.md §3).
/// Snapshots are sent strictly by targeted RPC (<c>Rpc.FilterInclude</c>).
/// </summary>
public static class VendorNet
{
	public static void SendSnapshot( Connection connection, VendorSnapshot snapshot )
	{
		if ( !connection.IsActive )
			return;

		var json = JsonSerializer.Serialize( snapshot );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveSnapshot( json );
		}
	}

	public static void SendClose( Connection connection )
	{
		if ( !connection.IsActive )
			return;

		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveClose();
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveSnapshot( string json )
	{
		VendorClient.Current?.ApplySnapshot( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveClose()
	{
		VendorClient.Current?.ApplyClose();
	}

	[Rpc.Host]
	public static void RequestBuy( string vendorId, string itemId, int quantity )
	{
		var ctx = Begin( 8, 1f );
		if ( ctx is null || string.IsNullOrWhiteSpace( vendorId ) || string.IsNullOrWhiteSpace( itemId ) )
			return;

		_ = RunBuy( ctx, vendorId, itemId, quantity );
	}

	[Rpc.Host]
	public static void RequestSell( string vendorId, string itemInstanceId )
	{
		var ctx = Begin( 8, 1f );
		if ( ctx is null || string.IsNullOrWhiteSpace( vendorId ) || !Guid.TryParse( itemInstanceId, out var instanceId ) )
			return;

		_ = RunSell( ctx, vendorId, instanceId );
	}

	[Rpc.Host]
	public static void RequestClose()
	{
		var ctx = Begin( 10, 1f );
		if ( ctx is not null )
			ctx.Server.VendorService!.Close( ctx.Connection );
	}

	static PlayerContext? Begin( int max, float perSeconds )
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.VendorService is null )
			return null;

		return ctx.RateLimit( "vendor", max, perSeconds ) ? ctx : null;
	}

	static async Task RunBuy( PlayerContext ctx, string vendorId, string itemId, int quantity )
	{
		var (_, messageKey, args) = await ctx.Server.VendorService!.TryBuy( ctx, vendorId, itemId, quantity );
		if ( messageKey is not null )
			ctx.Notify( messageKey, args );
	}

	static async Task RunSell( PlayerContext ctx, string vendorId, Guid instanceId )
	{
		var (_, messageKey, args) = await ctx.Server.VendorService!.TrySell( ctx, vendorId, instanceId );
		if ( messageKey is not null )
			ctx.Notify( messageKey, args );
	}
}
