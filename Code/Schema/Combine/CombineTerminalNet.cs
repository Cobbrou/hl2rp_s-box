#nullable enable

using System.Text.Json;

namespace Nexus.HL2.Combine;

/// <summary>
/// Targeted RPC network adapter for <see cref="CombineTerminal"/> sessions.
/// </summary>
public static class CombineTerminalNet
{
	public static void SendOpen( Connection connection, CombineTerminalSessionSnapshot snapshot )
	{
		if ( !connection.IsActive )
			return;

		var json = JsonSerializer.Serialize( snapshot );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveOpen( json );
		}
	}

	public static void SendUnits( Connection connection, List<CombineUnitSnapshot> units )
	{
		if ( !connection.IsActive )
			return;

		var json = JsonSerializer.Serialize( units );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveUnits( json );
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
	static void ReceiveOpen( string json )
	{
		EnsureClient()?.ApplyOpen( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveUnits( string json )
	{
		EnsureClient()?.ApplyUnits( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveClose()
	{
		EnsureClient()?.ApplyClose();
	}

	static CombineTerminalClient? EnsureClient()
	{
		var client = CombineTerminalClient.Current;
		if ( client is null && NexusServer.Current is { } server )
			client = server.GameObject.GetOrAddComponent<CombineTerminalClient>();
		return client;
	}

	[Rpc.Host]
	public static void RequestClose()
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.RateLimit( "hl2.terminal", 8, 1f ) )
			return;

		CombineTerminalSystem.Current?.CloseFor( ctx.Connection, sendRpc: true );
	}

	[Rpc.Host]
	public static void RequestRefreshUnits()
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || !ctx.RateLimit( "hl2.terminal", 4, 1f ) )
			return;

		CombineTerminalSystem.Current?.PushUnitsTo( ctx );
	}
}
