#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Persistence;
using Sandbox.Network;

namespace Nexus;

/// <summary>
/// Entry point of the gamemode. Put one on a GameObject in every game scene.
/// On the host it builds the services and handles connections; on clients it stays idle.
/// </summary>
[Title( "Nexus Server" ), Category( "Nexus" ), Icon( "dns" )]
public sealed class NexusServer : Component, Component.INetworkListener
{
	/// <summary>
	/// The server component of the active scene, or null. Resolved each call: no static state survives hotload.
	/// </summary>
	public static NexusServer? Current => Game.ActiveScene?.Get<NexusServer>();

	/// <summary>
	/// Save data to <see cref="FileSystem.Data"/> when playing in the editor. Off = demo mode (memory only).
	/// </summary>
	[Property] public bool PersistInEditor { get; set; } = true;

	/// <summary>
	/// Open a lobby when started outside a dedicated server, so other local instances can join.
	/// </summary>
	[Property] public bool StartLobby { get; set; } = true;

	public ServerMode Mode { get; private set; }

	/// <summary>
	/// True once the host services are up. Always false on clients.
	/// </summary>
	public bool IsReady { get; private set; }

	public IPersistenceProvider? Persistence { get; private set; }
	public DocumentMigrator? Migrator { get; private set; }
	public NexusLogger? Logger { get; private set; }
	public BanService? Bans { get; private set; }
	public AccountService? Accounts { get; private set; }

	protected override async Task OnLoad()
	{
		// The scene waits for this, so bans are loaded before anyone can connect.
		if ( !Networking.IsHost )
			return;

		await Boot();
	}

	protected override void OnStart()
	{
		if ( !IsReady || Mode == ServerMode.Dedicated || !StartLobby || Networking.IsActive )
			return;

		Networking.CreateLobby( new LobbyConfig() );
	}

	protected override void OnDestroy()
	{
		if ( !IsReady || Accounts is null )
			return;

		// Providers write synchronously for now, so this completes before the scene is gone.
		_ = Accounts.SaveAll();
		Logger?.Write( "server.stop", "Nexus server stopped" );
	}

	async Task Boot()
	{
		if ( IsReady )
			return;

		Mode = DetectMode();
		Migrator = new DocumentMigrator();
		Persistence = Mode == ServerMode.Demo
			? new MemoryPersistenceProvider()
			: new JsonFileProvider( FileSystem.Data, Migrator );
		Logger = new NexusLogger( Persistence );
		Bans = new BanService( Persistence, Logger );
		Accounts = new AccountService( Persistence, Logger );

		try
		{
			await Bans.Load();
		}
		catch ( Exception e )
		{
			// Fail closed: without a readable ban list nobody gets in, and the file is left untouched.
			Logger.Write( "server.boot_failed", $"Could not load the ban list, refusing all connections: {e.Message}" );
			return;
		}

		IsReady = true;
		Logger.Write( "server.start", $"Nexus started in {Mode} mode (persistent: {Persistence.IsDurable})",
			payload: new Dictionary<string, object?> { ["mode"] = Mode.ToString(), ["persistent"] = Persistence.IsDurable } );
	}

	ServerMode DetectMode()
	{
		if ( Application.IsDedicatedServer )
			return ServerMode.Dedicated;

		if ( Application.IsEditor && PersistInEditor )
			return ServerMode.Editor;

		return ServerMode.Demo;
	}

	bool Component.INetworkListener.AcceptConnection( Connection channel, ref string reason )
	{
		if ( !IsReady || Bans is null || !Bans.IsLoaded )
		{
			reason = Language.GetPhrase( "err.connection.not_ready", null );
			return false;
		}

		var ban = Bans.FindActiveBan( channel.SteamId, DateTime.UtcNow );
		if ( ban is null )
			return true;

		reason = ban.ExpiresAt is null
			? Language.GetPhrase( "err.connection.banned_permanent", new Dictionary<string, object> { ["Reason"] = ban.Reason } )
			: Language.GetPhrase( "err.connection.banned", new Dictionary<string, object> { ["Reason"] = ban.Reason, ["Expires"] = $"{ban.ExpiresAt:yyyy-MM-dd HH:mm} UTC" } );

		Logger?.Write( "connection.refused", $"{channel.Name} ({channel.SteamId}) refused: banned", LogActor.FromConnection( channel ),
			payload: new Dictionary<string, object?> { ["banId"] = ban.Id } );
		return false;
	}

	void Component.INetworkListener.OnConnected( Connection channel )
	{
		Logger?.Write( "connection.connected", $"{channel.Name} ({channel.SteamId}) connected", LogActor.FromConnection( channel ) );
	}

	void Component.INetworkListener.OnActive( Connection channel )
	{
		if ( !IsReady )
			return;

		_ = OpenAccount( channel );
	}

	void Component.INetworkListener.OnDisconnected( Connection channel )
	{
		if ( !IsReady || Accounts is null )
			return;

		Logger?.Write( "connection.disconnected", $"{channel.Name} ({channel.SteamId}) disconnected", LogActor.FromConnection( channel ) );
		_ = Accounts.Close( channel );
	}

	void Component.INetworkListener.OnBecameHost( Connection previousHost )
	{
		// Only reachable in a player-hosted lobby: the new host starts fresh, in memory.
		_ = Boot();
	}

	async Task OpenAccount( Connection channel )
	{
		if ( Accounts is null )
			return;

		try
		{
			var session = await Accounts.Open( channel );
			if ( session is null && channel.IsActive )
			{
				channel.Kick( Language.GetPhrase( "err.account.load_failed", null ) );
			}
		}
		catch ( Exception e )
		{
			Logger?.Write( "account.open_failed", $"Unexpected error opening {channel.SteamId}: {e.Message}", LogActor.FromConnection( channel ) );
			if ( channel.IsActive )
				channel.Kick( Language.GetPhrase( "err.account.load_failed", null ) );
		}
	}
}
