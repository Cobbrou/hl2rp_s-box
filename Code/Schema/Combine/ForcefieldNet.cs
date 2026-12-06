#nullable enable

using System.Text.Json;

namespace Nexus.HL2.Combine;

/// <summary>
/// Targeted RPC pushing each player's personal list of passable forcefield IDs (never leaking faction/CID rules).
/// </summary>
public static class ForcefieldNet
{
	public static void SendAccess( Connection connection, List<string> allowedForcefieldIds )
	{
		if ( !connection.IsActive )
			return;

		var json = JsonSerializer.Serialize( allowedForcefieldIds );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveAccess( json );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveAccess( string json )
	{
		var client = ForcefieldClient.Current;
		if ( client is null && NexusServer.Current is { } server )
			client = server.GameObject.GetOrAddComponent<ForcefieldClient>();

		client?.ApplyAccess( json );
	}
}
