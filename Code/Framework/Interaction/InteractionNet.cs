#nullable enable

using System;
using System.Text.Json;

namespace Nexus.Interaction;

/// <summary>
/// Network adapter for contextual interactions and timed progress bars (<see cref="InteractionService"/>).
/// </summary>
public static class InteractionNet
{
	public static void SendMenu( Connection connection, InteractionMenuSnapshot menu )
	{
		if ( !connection.IsActive )
			return;

		var json = JsonSerializer.Serialize( menu );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveMenu( json );
		}
	}

	public static void SendCloseMenu( Connection connection )
	{
		if ( !connection.IsActive )
			return;

		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveCloseMenu();
		}
	}

	public static void SendProgress( Connection connection, ProgressBarState state )
	{
		if ( !connection.IsActive )
			return;

		var json = JsonSerializer.Serialize( state );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveProgress( json );
		}
	}

	public static void SendInspect( Connection connection, InteractionInspectSnapshot inspect )
	{
		if ( !connection.IsActive )
			return;

		var json = JsonSerializer.Serialize( inspect );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveInspect( json );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveMenu( string json ) => InteractionClient.Current?.ApplyMenu( json );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveCloseMenu() => InteractionClient.Current?.ApplyCloseMenu();

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveProgress( string json ) => InteractionClient.Current?.ApplyProgress( json );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveInspect( string json ) => InteractionClient.Current?.ApplyInspect( json );

	[Rpc.Host]
	public static void RequestInteract( GameObject? hintTarget )
	{
		var ctx = Begin( 6, 1f );
		if ( ctx is not null )
			ctx.Server.Interaction!.HandleInteract( ctx, hintTarget );
	}

	[Rpc.Host]
	public static void RequestSelectOption( string targetId, string optionId )
	{
		var ctx = Begin( 6, 1f );
		if ( ctx is null || !Guid.TryParse( targetId, out var id ) || string.IsNullOrWhiteSpace( optionId ) )
			return;

		ctx.Server.Interaction!.HandleSelectOption( ctx, id, optionId );
	}

	[Rpc.Host]
	public static void RequestCancel()
	{
		var ctx = Begin( 6, 1f );
		if ( ctx is not null )
			ctx.Server.Interaction!.Cancel( ctx.Connection, "err.interaction.cancelled" );
	}

	static PlayerContext? Begin( int max, float perSeconds )
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		if ( ctx is null || !ctx.HasCharacter || ctx.Server.Interaction is null )
			return null;

		return ctx.RateLimit( "interaction", max, perSeconds ) ? ctx : null;
	}
}
