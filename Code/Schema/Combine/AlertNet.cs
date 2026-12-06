#nullable enable

namespace Nexus.HL2.Combine;

/// <summary>
/// Network adapter for the city-wide urban <see cref="AlertLevel"/> (public city state).
/// </summary>
public static class AlertNet
{
	public static void Broadcast( AlertLevel level, bool playSound )
	{
		ReceiveAlertLevel( (int)level, playSound );
	}

	public static void SendTo( Connection connection, AlertLevel level )
	{
		if ( !connection.IsActive )
			return;

		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveAlertLevel( (int)level, false );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveAlertLevel( int levelValue, bool playSound )
	{
		var level = System.Enum.IsDefined( typeof( AlertLevel ), levelValue )
			? (AlertLevel)levelValue
			: AlertLevel.CivilStability;

		var client = AlertClient.Current;
		if ( client is null && NexusServer.Current is { } server )
			client = server.GameObject.GetOrAddComponent<AlertClient>();

		client?.Apply( level, playSound );
	}

	[Rpc.Host]
	public static void RequestSetAlertLevel( int levelValue )
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.RateLimit( "hl2.alert", 2, 2f ) )
			return;

		if ( !System.Enum.IsDefined( typeof( AlertLevel ), levelValue ) )
			return;

		var system = AlertSystem.Current;
		if ( system is null )
			return;

		_ = RunSet( ctx, system, (AlertLevel)levelValue );
	}

	static async System.Threading.Tasks.Task RunSet( PlayerContext ctx, AlertSystem system, AlertLevel level )
	{
		var error = await system.Service.TrySetLevel( ctx, level );
		if ( error is not null )
			ctx.Notify( error );
	}
}
