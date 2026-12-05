#nullable enable

using System;
using System.Text.Json;

namespace Nexus.Characters;

/// <summary>
/// Delivers known names to one player at a time (targeted RPC). Never broadcast: a name a player
/// doesn't know must not reach their machine.
/// </summary>
public static class RecognitionNet
{
	/// <summary>
	/// Replace <paramref name="connection"/>'s list of known names. Host only.
	/// </summary>
	public static void Send( Connection connection, Dictionary<Guid, string> names )
	{
		var json = JsonSerializer.Serialize( names );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveKnownNames( json );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveKnownNames( string json )
	{
		RecognitionClient.Current?.Apply( json );
	}
}
