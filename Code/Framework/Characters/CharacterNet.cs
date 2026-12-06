#nullable enable

using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace Nexus.Characters;

/// <summary>
/// Network adapter of the character menu. Clients call the <c>Request*</c> RPCs; the host resolves the
/// caller, rate-limits, parses and delegates to <see cref="CharacterService"/>, then sends the caller
/// their new menu state by targeted RPC (docs/11-conventions.md §3). Arguments are strings: IDs are
/// parsed and checked on the host.
/// </summary>
public static class CharacterNet
{
	const int MaxRequestLength = 8192;

	/// <summary>
	/// Send <paramref name="ctx"/> their character menu. Host only.
	/// </summary>
	public static void SendState( PlayerContext ctx )
	{
		var characters = ctx.Server.Characters;
		if ( characters is null )
			return;

		var json = JsonSerializer.Serialize( characters.BuildMenuState( ctx.Session ) );
		using ( Rpc.FilterInclude( ctx.Connection ) )
		{
			ReceiveState( json );
		}

		var active = characters.GetActive( ctx.Connection );
		if ( active is not null )
			SendHealth( ctx.Connection, active.Health );
	}

	/// <summary>
	/// Push the active character's health strictly to its owning client (never public [Sync]). Host only.
	/// </summary>
	public static void SendHealth( Connection target, float health )
	{
		if ( !Networking.IsHost || !target.IsActive )
			return;

		using ( Rpc.FilterInclude( target ) )
		{
			ReceiveHealth( health );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveState( string json )
	{
		CharacterClient.Current?.Apply( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveHealth( float health )
	{
		CharacterClient.Current?.ApplyHealth( health );
	}

	/// <summary>
	/// Ask for the menu state again (e.g. when the menu opens).
	/// </summary>
	[Rpc.Host]
	public static void RequestState()
	{
		var ctx = Begin( 2, 1f );
		if ( ctx is not null )
			SendState( ctx );
	}

	/// <summary>
	/// <paramref name="json"/> is a serialized <see cref="CharacterCreateRequest"/>.
	/// </summary>
	[Rpc.Host]
	public static void RequestCreate( string json )
	{
		var ctx = Begin( 3, 1f );
		if ( ctx is null || !ctx.RateLimit( "character.create", 1, 3f ) )
			return;

		if ( string.IsNullOrEmpty( json ) || json.Length > MaxRequestLength )
			return;

		CharacterCreateRequest? request;
		try
		{
			request = JsonSerializer.Deserialize<CharacterCreateRequest>( json );
		}
		catch ( JsonException )
		{
			return;
		}

		if ( request is null )
			return;

		Run( ctx, characters => characters.Create( ctx.Session, request ) );
	}

	[Rpc.Host]
	public static void RequestPlay( string characterId )
	{
		var ctx = Begin( 3, 1f );
		if ( ctx is null || !Guid.TryParse( characterId, out var id ) )
			return;

		if ( IsWaitingToRespawn( ctx ) )
			return;

		var server = ctx.Server;
		Run( ctx, characters => characters.Load( ctx.Session, id, server.PlayerPrefab, c => server.FindSpawn( c.Faction ) ) );
	}

	[Rpc.Host]
	public static void RequestDelete( string characterId )
	{
		var ctx = Begin( 3, 1f );
		if ( ctx is null || !Guid.TryParse( characterId, out var id ) )
			return;

		Run( ctx, characters => characters.Delete( ctx.Session, id ) );
	}

	[Rpc.Host]
	public static void RequestRestore( string characterId )
	{
		var ctx = Begin( 3, 1f );
		if ( ctx is null || !Guid.TryParse( characterId, out var id ) )
			return;

		Run( ctx, characters => characters.Restore( ctx.Session, id ) );
	}

	/// <summary>
	/// Stop playing and go back to the character menu.
	/// </summary>
	[Rpc.Host]
	public static void RequestMenu()
	{
		var ctx = Begin( 3, 1f );
		if ( ctx is null || !ctx.HasCharacter || IsWaitingToRespawn( ctx ) )
			return;

		_ = Finish( ctx, async characters =>
		{
			await characters.Unload( ctx.Session );
			return null;
		} );
	}

	/// <summary>
	/// Resolve the caller and apply the shared rate limit. Null = drop the request silently.
	/// </summary>
	static PlayerContext? Begin( int max, float perSeconds )
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || ctx.Server.Characters is null )
			return null;

		return ctx.RateLimit( "character", max, perSeconds ) ? ctx : null;
	}

	/// <summary>
	/// A dead player can't leave for the menu or switch character: that would skip the respawn delay.
	/// Tells them so. Disconnecting still revives the character next time, at a spawn point.
	/// </summary>
	public static bool IsWaitingToRespawn( PlayerContext ctx )
	{
		if ( ctx.Server.Deaths?.IsDead( ctx.Connection ) != true )
			return false;

		ctx.Notify( "err.death.wait_respawn" );
		return true;
	}

	static void Run( PlayerContext ctx, Func<CharacterService, Task<CharacterResult>> action )
	{
		_ = Finish( ctx, async characters => await action( characters ) );
	}

	/// <summary>
	/// Run the operation, tell the player how it went and send them their new menu state.
	/// </summary>
	static async Task Finish( PlayerContext ctx, Func<CharacterService, Task<CharacterResult?>> action )
	{
		try
		{
			var result = await action( ctx.Server.Characters! );
			if ( result?.MessageKey is not null )
				ctx.Notify( result.MessageKey, result.Args );
		}
		catch ( Exception e )
		{
			ctx.Server.Logger?.Write( "character.error", $"Character request by {ctx.Connection.Name} failed: {e.Message}", ctx.Actor );
			ctx.Notify( "err.generic" );
		}

		if ( ctx.Connection.IsActive )
			SendState( ctx );
	}
}
