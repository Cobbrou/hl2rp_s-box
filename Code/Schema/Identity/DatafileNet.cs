#nullable enable

using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace Nexus.HL2.Identity;

/// <summary>
/// Network adapter for Combine datafiles (docs/04-mecaniques.md §4.2, docs/11-conventions.md §3).
/// Every host→client delivery uses <c>Rpc.FilterInclude</c> so citizens never receive datafile contents.
/// </summary>
public static class DatafileNet
{
	public static void SendDatafile( Connection connection, DatafileSnapshot snapshot )
	{
		if ( !connection.IsActive )
			return;

		var json = JsonSerializer.Serialize( snapshot );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveDatafile( json );
		}
	}

	public static void SendSearchResults( Connection connection, List<DatafileSummary> results )
	{
		if ( !connection.IsActive )
			return;

		var json = JsonSerializer.Serialize( results );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveSearchResults( json );
		}
	}

	public static void SendBolList( Connection connection, List<DatafileSummary> bols )
	{
		if ( !connection.IsActive )
			return;

		var json = JsonSerializer.Serialize( bols );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveBolList( json );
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
	static void ReceiveDatafile( string json )
	{
		EnsureClient()?.ApplyDatafile( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveSearchResults( string json )
	{
		EnsureClient()?.ApplySearchResults( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveBolList( string json )
	{
		EnsureClient()?.ApplyBolList( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveClear()
	{
		EnsureClient()?.Clear();
	}

	static DatafileClient? EnsureClient()
	{
		var client = DatafileClient.Current;
		if ( client is null && NexusServer.Current is { } server )
			client = server.GameObject.GetOrAddComponent<DatafileClient>();
		return client;
	}

	[Rpc.Host]
	public static void RequestSearch( string query )
	{
		var ctx = Begin( 6, 1f );
		if ( ctx is null || DatafileSystem.Current is not { } sys )
			return;

		if ( !DatafileService.CanView( ctx ) )
		{
			ctx.Notify( "err.command.no_permission" );
			return;
		}

		var results = sys.Service.Search( query );
		SendSearchResults( ctx.Connection, results );
	}

	[Rpc.Host]
	public static void RequestOpen( string cid )
	{
		var ctx = Begin( 6, 1f );
		if ( ctx is null || DatafileSystem.Current is not { } sys )
			return;

		if ( !DatafileService.CanView( ctx ) )
		{
			ctx.Notify( "err.command.no_permission" );
			return;
		}

		var record = sys.Service.GetByCid( cid );
		if ( record is null )
		{
			ctx.Notify( "err.hl2.datafile.not_found" );
			return;
		}

		ctx.Server.Logger?.Write( "datafile.view",
			$"{ctx.Character?.Name ?? ctx.Connection.Name} opened datafile CID #{record.Cid}",
			ctx.Actor,
			payload: new Dictionary<string, object?> { ["cid"] = record.Cid } );

		SendDatafile( ctx.Connection, sys.Service.BuildSnapshot( ctx, record ) );
	}

	[Rpc.Host]
	public static void RequestBolList()
	{
		var ctx = Begin( 6, 1f );
		if ( ctx is null || DatafileSystem.Current is not { } sys )
			return;

		if ( !DatafileService.CanView( ctx ) )
			return;

		SendBolList( ctx.Connection, sys.Service.ListActiveBols() );
	}

	[Rpc.Host]
	public static void RequestAddEntry( string cid, string type, string text )
	{
		var ctx = Begin( 4, 2f );
		if ( ctx is null || DatafileSystem.Current is not { } sys )
			return;

		_ = RunAddEntry( ctx, sys, cid, type, text );
	}

	[Rpc.Host]
	public static void RequestAdjustLoyalty( string cid, int delta, string reason )
	{
		var ctx = Begin( 4, 2f );
		if ( ctx is null || DatafileSystem.Current is not { } sys )
			return;

		_ = RunAdjustLoyalty( ctx, sys, cid, delta, reason );
	}

	[Rpc.Host]
	public static void RequestToggleFlag( string cid, string flag, string reason )
	{
		var ctx = Begin( 4, 2f );
		if ( ctx is null || DatafileSystem.Current is not { } sys )
			return;

		_ = RunToggleFlag( ctx, sys, cid, flag, reason );
	}

	[Rpc.Host]
	public static void RequestDeleteEntry( string cid, string entryIdRaw )
	{
		var ctx = Begin( 4, 2f );
		if ( ctx is null || DatafileSystem.Current is not { } sys )
			return;

		if ( !Guid.TryParse( entryIdRaw, out var entryId ) )
			return;

		_ = RunDeleteEntry( ctx, sys, cid, entryId );
	}

	static async Task RunAddEntry( PlayerContext ctx, DatafileSystem sys, string cid, string type, string text )
	{
		var (ok, error, record) = await sys.Service.TryAddEntry( ctx, cid, type, text );
		if ( !ok )
		{
			if ( error is not null )
				ctx.Notify( error );
			return;
		}

		ctx.Notify( "hl2.datafile.entry_added" );
		if ( record is not null )
			SendDatafile( ctx.Connection, sys.Service.BuildSnapshot( ctx, record ) );
	}

	static async Task RunAdjustLoyalty( PlayerContext ctx, DatafileSystem sys, string cid, int delta, string reason )
	{
		var (ok, error, record) = await sys.Service.TryAdjustLoyalty( ctx, cid, delta, reason );
		if ( !ok )
		{
			if ( error is not null )
				ctx.Notify( error );
			return;
		}

		ctx.Notify( "hl2.datafile.loyalty_updated" );
		if ( record is not null )
			SendDatafile( ctx.Connection, sys.Service.BuildSnapshot( ctx, record ) );
	}

	static async Task RunToggleFlag( PlayerContext ctx, DatafileSystem sys, string cid, string flag, string reason )
	{
		var (ok, error, record) = await sys.Service.TryToggleFlag( ctx, cid, flag, reason );
		if ( !ok )
		{
			if ( error is not null )
				ctx.Notify( error );
			return;
		}

		ctx.Notify( "hl2.datafile.flag_updated" );
		if ( record is not null )
			SendDatafile( ctx.Connection, sys.Service.BuildSnapshot( ctx, record ) );
		SendBolList( ctx.Connection, sys.Service.ListActiveBols() );
	}

	static async Task RunDeleteEntry( PlayerContext ctx, DatafileSystem sys, string cid, Guid entryId )
	{
		var (ok, error, record) = await sys.Service.TryDeleteEntry( ctx, cid, entryId );
		if ( !ok )
		{
			if ( error is not null )
				ctx.Notify( error );
			return;
		}

		ctx.Notify( "hl2.datafile.entry_deleted" );
		if ( record is not null )
			SendDatafile( ctx.Connection, sys.Service.BuildSnapshot( ctx, record ) );
	}

	static PlayerContext? Begin( int max, float perSeconds )
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter )
			return null;

		if ( ctx.Server.IsPawnIncapacitated( ctx.Connection ) )
		{
			ctx.Notify( "err.pawn.incapacitated" );
			return null;
		}

		return ctx.RateLimit( "hl2.datafile", max, perSeconds ) ? ctx : null;
	}
}
