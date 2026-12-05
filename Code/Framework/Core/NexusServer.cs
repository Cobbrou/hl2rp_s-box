#nullable enable

using System;
using System.Text.Json;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Commands;
using Nexus.Factions;
using Nexus.Persistence;
using Nexus.Player;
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

	/// <summary>
	/// Prefab spawned for each player. Its root needs a <see cref="NexusPawn"/>.
	/// </summary>
	[Property] public GameObject? PlayerPrefab { get; set; }

	public ServerMode Mode { get; private set; }

	/// <summary>
	/// True once the host services are up. Always false on clients.
	/// </summary>
	public bool IsReady { get; private set; }

	/// <summary>
	/// Faction content. Built on host and clients, since the UI needs it too.
	/// </summary>
	public FactionRegistry? Factions { get; private set; }

	public ServerConfig? Config { get; private set; }
	public IPersistenceProvider? Persistence { get; private set; }
	public DocumentMigrator? Migrator { get; private set; }
	public NexusLogger? Logger { get; private set; }
	public RateLimiter? RateLimiter { get; private set; }
	public PermissionService? PermissionService { get; private set; }
	public BanService? Bans { get; private set; }
	public AccountService? Accounts { get; private set; }
	public CommandRegistry? Commands { get; private set; }
	public PawnService? Pawns { get; private set; }

	protected override async Task OnLoad()
	{
		Factions = FactionRegistry.Load();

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

		Factions ??= FactionRegistry.Load();
		foreach ( var problem in Factions.Problems )
			Logger.Write( "content.invalid", problem );

		try
		{
			Config = await Persistence.LoadConfig();
			if ( Config is null )
			{
				Config = new ServerConfig();
				await Persistence.SaveConfig( Config );
			}

			Bans = new BanService( Persistence, Logger );
			await Bans.Load();
		}
		catch ( Exception e )
		{
			// Fail closed: nobody gets in, and the unreadable file is left untouched.
			Logger.Write( "server.boot_failed", $"Could not load config or bans, refusing all connections: {e.Message}" );
			return;
		}

		RateLimiter = new RateLimiter( () => RealTime.Now );
		PermissionService = new PermissionService( Config, localHostIsOwner: Mode != ServerMode.Dedicated );
		Accounts = new AccountService( Persistence, Logger );
		Pawns = new PawnService( Scene, Logger );
		Commands = new CommandRegistry( Accounts, Logger );
		AdminCommands.Register( Commands, Pawns );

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

	/// <summary>
	/// The context of a connected player whose account is loaded, or null. First step of every host entry point.
	/// </summary>
	public PlayerContext? Resolve( Connection? connection )
	{
		if ( !IsReady || connection is null || Accounts is null )
			return null;

		var session = Accounts.Get( connection );
		return session is null ? null : new PlayerContext( this, session );
	}

	/// <summary>
	/// Run a command line for <paramref name="connection"/> and tell them how it went. Host only.
	/// </summary>
	public void ExecuteCommand( Connection connection, string line )
	{
		if ( !Networking.IsHost || Commands is null )
			return;

		var ctx = Resolve( connection );
		if ( ctx is null )
			return;

		var result = Commands.Execute( ctx, line );
		if ( result.MessageKey is not null )
			ctx.Notify( result.MessageKey, result.Args );
	}

	/// <summary>
	/// Send a localized message to one player. The client translates it, so it shows in their language.
	/// </summary>
	public void Notify( Connection connection, string key, Dictionary<string, string>? args = null )
	{
		var json = args is null ? "" : JsonSerializer.Serialize( args );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveNotification( key, json );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void ReceiveNotification( string key, string argsJson )
	{
		var data = new Dictionary<string, object>();
		if ( !string.IsNullOrEmpty( argsJson ) )
		{
			foreach ( var (name, value) in JsonSerializer.Deserialize<Dictionary<string, string>>( argsJson ) ?? new() )
				data[name] = value;
		}

		// 🔍 Console only until the notification UI exists (M1).
		Log.Info( $"[Nexus] {Language.GetPhrase( key, data )}" );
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

		_ = OnPlayerActive( channel );
	}

	void Component.INetworkListener.OnDisconnected( Connection channel )
	{
		if ( !IsReady || Accounts is null )
			return;

		Logger?.Write( "connection.disconnected", $"{channel.Name} ({channel.SteamId}) disconnected", LogActor.FromConnection( channel ) );
		Pawns?.Despawn( channel );
		RateLimiter?.Forget( channel.Id );
		_ = Accounts.Close( channel );
	}

	void Component.INetworkListener.OnBecameHost( Connection previousHost )
	{
		// Only reachable in a player-hosted lobby: the new host starts fresh, in memory.
		_ = Boot();
	}

	async Task OnPlayerActive( Connection channel )
	{
		if ( Accounts is null )
			return;

		try
		{
			var session = await Accounts.Open( channel );
			if ( session is null )
			{
				if ( channel.IsActive )
					channel.Kick( Language.GetPhrase( "err.account.load_failed", null ) );
				return;
			}

			// M0: spawn straight away. From M1 the pawn only spawns once a character is selected.
			SpawnPawn( channel );
		}
		catch ( Exception e )
		{
			Logger?.Write( "account.open_failed", $"Unexpected error opening {channel.SteamId}: {e.Message}", LogActor.FromConnection( channel ) );
			if ( channel.IsActive )
				channel.Kick( Language.GetPhrase( "err.account.load_failed", null ) );
		}
	}

	void SpawnPawn( Connection channel )
	{
		if ( Pawns is null )
			return;

		if ( !PlayerPrefab.IsValid() )
		{
			Logger?.Write( "pawn.spawn_failed", "NexusServer has no PlayerPrefab set" );
			return;
		}

		Pawns.Spawn( channel, PlayerPrefab, Pawns.FindSpawn( WorldTransform ) );
	}
}
