#nullable enable

using System.Globalization;
using System.Text.Json;

namespace Nexus.Chat;

/// <summary>
/// Network adapter of the chat. Clients send what they typed with <see cref="RequestSay"/>; the host resolves
/// the caller, rate-limits and delegates to <see cref="ChatService"/>, which delivers each message by targeted
/// RPC to its recipients only (never broadcast: a message must not even reach a player who can't hear it).
/// </summary>
public static class ChatNet
{
	/// <summary>
	/// Hard cap on what a client may send, before cleaning. The configured limit is checked by the service.
	/// </summary>
	const int MaxRequestLength = 2048;

	/// <summary>
	/// Deliver one personalised line to one player. Host only.
	/// </summary>
	public static void Send( Connection connection, ChatLine line )
	{
		var json = JsonSerializer.Serialize( line );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveLine( json );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveLine( string json )
	{
		ChatClient.Current?.Add( json );
	}

	/// <summary>
	/// Say something: speech, a chat command (<c>/me</c>) or any other command (<c>/charmenu</c>).
	/// </summary>
	[Rpc.Host]
	public static void RequestSay( string text )
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		var chat = ctx?.Server.Chat;
		if ( ctx is null || chat is null || !ctx.RateLimit( "chat.request", 5, 1f ) )
			return;

		if ( string.IsNullOrEmpty( text ) )
			return;

		if ( text.Length > MaxRequestLength )
		{
			ctx.Notify( "err.chat.too_long", new() { ["Max"] = ctx.Server.Config?.Chat.MaxLength.ToString( CultureInfo.InvariantCulture ) ?? "" } );
			return;
		}

		var result = chat.Say( ctx, text );
		if ( result.MessageKey is not null )
			ctx.Notify( result.MessageKey, result.Args );
	}

	/// <summary>
	/// Ask for the commands this player may use, for autocompletion.
	/// </summary>
	[Rpc.Host]
	public static void RequestCommands()
	{
		var ctx = NexusServer.Current?.Resolve( Rpc.Caller );
		var chat = ctx?.Server.Chat;
		if ( ctx is null || chat is null || !ctx.RateLimit( "chat.commands", 1, 2f ) )
			return;

		var json = JsonSerializer.Serialize( chat.ListCommands( ctx ) );
		using ( Rpc.FilterInclude( ctx.Connection ) )
		{
			ReceiveCommands( json );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveCommands( string json )
	{
		ChatClient.Current?.ApplyCommands( json );
	}
}
