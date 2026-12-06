#nullable enable

namespace Nexus.Player;

/// <summary>
/// Network adapter of the death cycle (docs/04-mecaniques.md §1.3). The host pushes the timers to the dead
/// player only (targeted RPC); the client asks to respawn once the delay is over, the host checks it again.
/// </summary>
public static class DeathNet
{
	/// <summary>
	/// Tell <paramref name="target"/> they died and when they may respawn. Host only.
	/// </summary>
	public static void SendDeath( Connection target, float respawnInSeconds, float autoRespawnInSeconds )
	{
		if ( !Networking.IsHost || !target.IsActive )
			return;

		using ( Rpc.FilterInclude( target ) )
		{
			ReceiveDeath( respawnInSeconds, autoRespawnInSeconds );
		}
	}

	/// <summary>
	/// Tell <paramref name="target"/> they are alive again. Host only.
	/// </summary>
	public static void SendAlive( Connection target )
	{
		if ( !Networking.IsHost || !target.IsActive )
			return;

		using ( Rpc.FilterInclude( target ) )
		{
			ReceiveAlive();
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveDeath( float respawnInSeconds, float autoRespawnInSeconds )
	{
		DeathClient.Current?.ApplyDeath( respawnInSeconds, autoRespawnInSeconds );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveAlive()
	{
		DeathClient.Current?.ApplyAlive();
	}

	/// <summary>
	/// The dead player asks to respawn. Refused (with a notice) while the delay is not over.
	/// </summary>
	[Rpc.Host]
	public static void RequestRespawn()
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.Deaths is null )
			return;

		if ( !ctx.RateLimit( "death.respawn", 2, 1f ) )
			return;

		var error = ctx.Server.Deaths.TryRespawn( ctx );
		if ( error is not null )
			ctx.Notify( error );
	}
}
