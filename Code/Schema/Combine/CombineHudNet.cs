#nullable enable

using System.Text.Json;

namespace Nexus.HL2.Combine;

/// <summary>
/// Targeted host→client RPC adapter for the Civil Protection visor HUD.
/// </summary>
public static class CombineHudNet
{
	public static void SendSnapshot( Connection connection, CombineHudSnapshot snapshot )
	{
		if ( !connection.IsActive )
			return;

		var json = JsonSerializer.Serialize( snapshot );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveSnapshot( json );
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
		EnsureClient()?.Apply( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveClear()
	{
		EnsureClient()?.Clear();
	}

	static CombineHudClient? EnsureClient()
	{
		var client = CombineHudClient.Current;
		if ( client is null && NexusServer.Current is { } server )
			client = server.GameObject.GetOrAddComponent<CombineHudClient>();
		return client;
	}
}
