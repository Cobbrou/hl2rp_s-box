#nullable enable

using System.Threading.Tasks;

namespace Nexus.Economy;

/// <summary>
/// Network adapter for the character wallet (docs/11-conventions.md §3).
/// Balances are sent strictly by targeted RPC (<c>Rpc.FilterInclude</c>) — never in a <c>[Sync]</c>.
/// </summary>
public static class WalletNet
{
	public static void SendBalance( Connection connection, int balance )
	{
		if ( !connection.IsActive )
			return;

		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveBalance( balance );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveBalance( int balance )
	{
		WalletClient.Current?.ApplyBalance( balance );
	}

	[Rpc.Host]
	public static void RequestRefresh()
	{
		var ctx = Begin( 4, 1f );
		if ( ctx is not null )
			ctx.Server.Wallet!.RefreshPlayer( ctx.Connection );
	}

	[Rpc.Host]
	public static void RequestWithdraw( int amount )
	{
		var ctx = Begin( 5, 1f );
		if ( ctx is null )
			return;

		_ = RunWithdraw( ctx, amount );
	}

	[Rpc.Host]
	public static void RequestPay( int amount )
	{
		var ctx = Begin( 5, 1f );
		if ( ctx is null )
			return;

		var result = ctx.Server.Wallet!.TryPayLookedAt( ctx, amount );
		if ( result.MessageKey is not null )
			ctx.Notify( result.MessageKey, result.Args );
	}

	static PlayerContext? Begin( int max, float perSeconds )
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.Wallet is null )
			return null;

		return ctx.RateLimit( "economy", max, perSeconds ) ? ctx : null;
	}

	static async Task RunWithdraw( PlayerContext ctx, int amount )
	{
		var result = await ctx.Server.Wallet!.TryWithdrawToItem( ctx, amount );
		if ( result.MessageKey is not null )
			ctx.Notify( result.MessageKey, result.Args );
	}
}
