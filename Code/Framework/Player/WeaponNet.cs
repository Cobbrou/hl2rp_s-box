#nullable enable

namespace Nexus.Player;

/// <summary>
/// Network adapter for weapons (docs/04-mecaniques.md §8): resolves the caller, rate limits and delegates to
/// <see cref="WeaponService"/>, which decides everything on the host.
/// </summary>
public static class WeaponNet
{
	[Rpc.Host]
	public static void RequestToggleRaise()
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.Weapons is null )
			return;

		if ( !ctx.RateLimit( "weapon.raise", 4, 1f ) )
			return;

		Report( ctx, ctx.Server.Weapons.ToggleRaise( ctx ) );
	}

	[Rpc.Host]
	public static void RequestFire()
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.Weapons is null )
			return;

		// The weapon's own fire interval is enforced by the service; this only caps flooding.
		if ( !ctx.RateLimit( "weapon.fire", 15, 1f ) )
			return;

		Report( ctx, ctx.Server.Weapons.Fire( ctx ) );
	}

	[Rpc.Host]
	public static void RequestReload()
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.Weapons is null )
			return;

		if ( !ctx.RateLimit( "weapon.reload", 3, 1f ) )
			return;

		Report( ctx, ctx.Server.Weapons.Reload( ctx ) );
	}

	[Rpc.Host]
	public static void RequestShove()
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.Weapons is null )
			return;

		if ( !ctx.RateLimit( "weapon.shove", 4, 1f ) )
			return;

		Report( ctx, ctx.Server.Weapons.Shove( ctx ) );
	}

	static void Report( PlayerContext ctx, string? errorKey )
	{
		if ( !string.IsNullOrEmpty( errorKey ) )
			ctx.Notify( errorKey );
	}
}
