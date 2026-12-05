#nullable enable

using System.Threading.Tasks;

namespace Nexus.Items;

/// <summary>
/// Network adapter for ground items (<see cref="WorldItemService"/>).
/// </summary>
public static class WorldItemNet
{
	[Rpc.Host]
	public static void RequestPickup( GameObject? target )
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.WorldItems is null )
			return;

		if ( !ctx.RateLimit( "world_item", 6, 1f ) )
			return;

		var worldItem = target.IsValid() ? target.GetComponent<WorldItem>() : null;
		if ( worldItem is null )
			return;

		_ = RunPickup( ctx, worldItem );
	}

	static async Task RunPickup( PlayerContext ctx, WorldItem worldItem )
	{
		var result = await ctx.Server.WorldItems!.TryPickup( ctx, worldItem );
		if ( result.MessageKey is not null )
			ctx.Notify( result.MessageKey, result.Args );
	}
}
