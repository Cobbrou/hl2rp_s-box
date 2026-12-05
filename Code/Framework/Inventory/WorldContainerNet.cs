#nullable enable

namespace Nexus.Inventory;

/// <summary>
/// Network adapter for persistent map containers (<see cref="WorldContainerService"/>).
/// </summary>
public static class WorldContainerNet
{
	[Rpc.Host]
	public static void RequestOpen( GameObject? target )
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.WorldContainers is null )
			return;

		if ( !ctx.RateLimit( "container", 5, 1f ) )
			return;

		var container = target.IsValid() ? target.GetComponent<WorldContainer>() : null;
		if ( container is null )
			return;

		var result = ctx.Server.WorldContainers.TryOpen( ctx, container );
		if ( !result.Ok && result.MessageKey is not null )
			ctx.Notify( result.MessageKey, result.Args );
	}
}
