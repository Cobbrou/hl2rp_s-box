#nullable enable

using System;
using System.Text.Json;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Admin;
using Nexus.Characters;
using Nexus.Chat;
using Nexus.Commands;
using Nexus.Doors;
using Nexus.Economy;
using Nexus.Factions;
using Nexus.Interaction;
using Nexus.Inventory;
using Nexus.Items;
using Nexus.Items.Behaviors;
using Nexus.Persistence;
using Nexus.Player;
using Nexus.UI;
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
	/// A dedicated server always opens one: the engine does not do it for the game.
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

	/// <summary>
	/// Item behaviors and item definitions. Built on host and clients so UI tooltips and actions match host rules.
	/// </summary>
	public ItemBehaviorRegistry? ItemBehaviors { get; private set; }
	public ItemRegistry? Items { get; private set; }
	public VendorRegistry? Vendors { get; private set; }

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
	public CharacterService? Characters { get; private set; }
	public RecognitionService? Recognition { get; private set; }
	public ChatService? Chat { get; private set; }
	public InventoryService? Inventory { get; private set; }
	public WorldItemService? WorldItems { get; private set; }
	public WorldStateService? WorldState { get; private set; }
	public WorldContainerService? WorldContainers { get; private set; }
	public InteractionService? Interaction { get; private set; }
	public WalletService? Wallet { get; private set; }
	public VendorService? VendorService { get; private set; }
	public SalaryService? Salaries { get; private set; }
	public DoorService? Doors { get; private set; }
	public DeathService? Deaths { get; private set; }
	public DamageService? Damage { get; private set; }
	public WeaponService? Weapons { get; private set; }
	public StartingKitService? StartingKits { get; private set; }
	public MovementMonitor? Movement { get; private set; }
	public FallDamageTracker? Falls { get; private set; }

	TimeSince sincePositionCapture;
	TimeSince sinceAutosave;
	TimeSince sinceWorldCleanup;
	TimeSince sinceSalaryTick;
	TimeSince sinceDeathTick;
	TimeSince sinceMovementSample;
	TimeSince sinceFallSample;

	protected override void OnAwake()
	{
		// Every machine holds its own copy of its character menu.
		GameObject.GetOrAddComponent<CharacterClient>();
		GameObject.GetOrAddComponent<RecognitionClient>();
		GameObject.GetOrAddComponent<ChatClient>();
		GameObject.GetOrAddComponent<InventoryClient>();
		GameObject.GetOrAddComponent<InteractionClient>();
		GameObject.GetOrAddComponent<WalletClient>();
		GameObject.GetOrAddComponent<VendorClient>();
		GameObject.GetOrAddComponent<DeathClient>();
		GameObject.GetOrAddComponent<AdminClient>();
		NexusUi.EnsureCreated( Scene );
	}

	protected override async Task OnLoad()
	{
		Factions = FactionRegistry.Load();
		LoadItems();
		Vendors = VendorRegistry.Load();

		// The scene waits for this, so bans are loaded before anyone can connect.
		if ( !Networking.IsHost )
			return;

		await Boot();
	}

	void LoadItems()
	{
		ItemBehaviors = new ItemBehaviorRegistry();
		DefaultItemBehaviors.Register( ItemBehaviors );

		foreach ( var hook in ItemHooks() )
		{
			try
			{
				hook.RegisterItemBehaviors( ItemBehaviors );
			}
			catch ( Exception e )
			{
				Log.Warning( $"[Nexus] Item behaviors of {hook.GetType().Name} rejected: {e.Message}" );
			}
		}

		Items = ItemRegistry.Load( ItemBehaviors );
	}

	protected override void OnStart()
	{
		if ( !IsReady || Networking.IsActive )
			return;

		// On a dedicated server, CreateLobby starts the dedicated socket (Networking.CreateDedicatedServer
		// in the engine). Without it the server never accepts connections ("Not Connected").
		if ( Mode != ServerMode.Dedicated && !StartLobby )
			return;

		Networking.CreateLobby( new LobbyConfig() );
	}

	protected override void OnDestroy()
	{
		if ( !IsReady || Accounts is null )
			return;

		// Providers write synchronously for now, so this completes before the scene is gone.
		_ = Inventory?.SaveDirty();
		_ = WorldState?.SaveIfDirty();
		_ = Characters?.SaveActive();
		_ = Accounts.SaveAll();
		Logger?.Write( "server.stop", "Nexus server stopped" );
	}

	protected override void OnUpdate()
	{
		if ( !IsReady || Characters is null )
			return;

		if ( sincePositionCapture > 1f )
		{
			sincePositionCapture = 0;
			Characters.CapturePositions();
		}

		if ( sinceAutosave > Math.Max( 10, Characters.Rules.AutosaveSeconds ) )
		{
			sinceAutosave = 0;
			_ = Characters.SaveActive();
			_ = Inventory?.SaveDirty();
			_ = WorldState?.SaveIfDirty();
		}

		if ( sinceWorldCleanup > 10f )
		{
			sinceWorldCleanup = 0;
			WorldItems?.CleanupExpired();
		}

		if ( sinceSalaryTick > 5f )
		{
			var elapsed = (float)sinceSalaryTick;
			sinceSalaryTick = 0;
			Salaries?.Tick( elapsed );
		}

		if ( sinceDeathTick > 0.25f )
		{
			sinceDeathTick = 0;
			Deaths?.Tick( ResolveById );
		}

		if ( Movement is not null && Config is not null && sinceMovementSample > Math.Max( 0.1f, Config.Movement.SampleSeconds ) )
		{
			sinceMovementSample = 0;
			SampleMovement();
		}

		if ( sinceFallSample > FallSampleSeconds )
		{
			sinceFallSample = 0;
			SampleFalls();
		}

		Inventory?.ValidateOpenContainers( Resolve );
		VendorService?.Tick( Resolve );
		Interaction?.Tick();
		SendKnownNames();
	}

	/// <summary>
	/// Every <see cref="ICharacterHooks"/> of the scene: components and systems alike.
	/// </summary>
	IEnumerable<ICharacterHooks> CharacterHooks()
	{
		var all = new List<ICharacterHooks>();
		Scene.RunEvent<ICharacterHooks>( all.Add );
		return all;
	}

	IEnumerable<IChatHooks> ChatHooks()
	{
		var all = new List<IChatHooks>();
		Scene.RunEvent<IChatHooks>( all.Add );
		return all;
	}

	public IEnumerable<IItemHooks> ItemHooks()
	{
		var all = new List<IItemHooks>();
		Scene.RunEvent<IItemHooks>( all.Add );
		return all;
	}

	public IEnumerable<IInventoryHooks> InventoryHooks()
	{
		var all = new List<IInventoryHooks>();
		Scene.RunEvent<IInventoryHooks>( all.Add );
		return all;
	}

	public IEnumerable<IInteractionHooks> InteractionHooks()
	{
		var all = new List<IInteractionHooks>();
		Scene.RunEvent<IInteractionHooks>( all.Add );
		return all;
	}

	public IEnumerable<IVendorHooks> VendorHooks()
	{
		var all = new List<IVendorHooks>();
		Scene.RunEvent<IVendorHooks>( all.Add );
		return all;
	}

	public IEnumerable<IDoorHooks> DoorHooks()
	{
		var all = new List<IDoorHooks>();
		Scene.RunEvent<IDoorHooks>( all.Add );
		return all;
	}

	public IEnumerable<ICommandHooks> CommandHooks()
	{
		var all = new List<ICommandHooks>();
		Scene.RunEvent<ICommandHooks>( all.Add );
		return all;
	}

	public IEnumerable<ICombatHooks> CombatHooks()
	{
		var all = new List<ICombatHooks>();
		Scene.RunEvent<ICombatHooks>( all.Add );
		return all;
	}

	/// <summary>
	/// True if <paramref name="connection"/>'s pawn is restrained or unconscious.
	/// </summary>
	public bool IsPawnIncapacitated( Connection connection )
	{
		var pawn = Pawns?.Get( connection );
		return pawn is not null && pawn.IsValid() && pawn.IsIncapacitated;
	}

	/// <summary>
	/// Push known names to the players whose list changed (targeted, see RecognitionNet).
	/// </summary>
	void SendKnownNames()
	{
		if ( Recognition is null || Accounts is null )
			return;

		var online = Accounts.Sessions.Select( s => s.Connection ).ToList();
		foreach ( var (connectionId, names) in Recognition.TakePending( online.Select( c => c.Id ) ) )
		{
			var connection = online.FirstOrDefault( c => c.Id == connectionId );
			if ( connection is not null && connection.IsActive )
				RecognitionNet.Send( connection, names );
		}
	}

	/// <summary>
	/// A spawn point of the map for a member of <paramref name="factionId"/> (its <see cref="FactionDefinition.SpawnTags"/>),
	/// any spawn point if none matches, or this object's position if the map has none. Host only.
	/// </summary>
	public Transform FindSpawn( string? factionId = null )
	{
		var tags = string.IsNullOrEmpty( factionId ) ? null : Factions?.Get( factionId )?.SpawnTags;
		return Pawns?.FindSpawn( WorldTransform, tags ) ?? WorldTransform;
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

		if ( ItemBehaviors is null || Items is null )
			LoadItems();
		Vendors ??= VendorRegistry.Load();

		foreach ( var problem in ItemBehaviors!.Problems )
			Logger.Write( "content.invalid", problem );
		foreach ( var problem in Items!.Problems )
			Logger.Write( "content.invalid", problem );
		foreach ( var problem in Vendors.Problems )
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
		PermissionService = new PermissionService( Config, Factions, localHostIsOwner: Mode != ServerMode.Dedicated );
		Accounts = new AccountService( Persistence, Logger );
		Pawns = new PawnService( Scene, Logger );
		Movement = new MovementMonitor( () => Config?.Movement ?? new MovementSettings(), () => RealTime.Now );
		Pawns.HostMoved += Movement.Exempt;
		Falls = new FallDamageTracker( () => Config?.FallDamage ?? new FallDamageSettings(), () => RealTime.Now );
		Pawns.HostMoved += Falls.Exempt;
		Characters = new CharacterService( Persistence, Logger, Factions, Config.Characters, Pawns,
			CharacterHooks, () => Scene.Source?.ResourcePath ?? Scene.Name );

		try
		{
			await Characters.LoadNameIndex();
		}
		catch ( Exception e )
		{
			// Not fatal: names already taken by unreadable characters may be reused, which staff can fix.
			Logger.Write( "character.load_failed", $"Could not build the character name index: {e.Message}" );
		}

		Commands = new CommandRegistry( Accounts, Logger );
		AdminCommands.Register( Commands, Pawns );
		ModerationCommands.Register( Commands, Accounts, Bans, PermissionService, Characters );
		Commands.CharacterName = session =>
		{
			var ch = Characters.GetActive( session.Connection );
			return ch is null ? null : Characters.DisplayName( ch );
		};
		Recognition = new RecognitionService( Characters, Factions, Logger );
		CharacterCommands.Register( Commands, Characters, Recognition, Pawns );
		CharacterAdminCommands.Register( Commands, Accounts, Characters, Factions );

		var chatClasses = new ChatRegistry();
		DefaultChatClasses.Register( chatClasses );
		foreach ( var hook in ChatHooks() )
		{
			try
			{
				hook.RegisterChatClasses( chatClasses );
			}
			catch ( Exception e )
			{
				// A broken schema class must not keep the server down: skip it and say so.
				Logger.Write( "content.invalid", $"Chat classes of {hook.GetType().Name} rejected: {e.Message}" );
			}
		}

		var permissions = PermissionService;
		var characters = Characters;
		Chat = new ChatService( chatClasses, Config.Chat, Accounts, Characters, Recognition, Pawns, Commands, Logger,
			ChatHooks, ( session, node ) => permissions.Has( session, characters.GetActive( session.Connection ), node ),
			ChatNet.Send, () => RealTime.Now );

		Inventory = new InventoryService(
			Persistence, Logger, Items!, ItemBehaviors!, Config.Inventory, Accounts, Characters,
			ItemHooks, InventoryHooks,
			( session, node ) => permissions.Has( session, characters.GetActive( session.Connection ), node ),
			Notify,
			InventoryNet.SendSnapshot, InventoryNet.SendCloseSecondary, InventoryNet.SendClear );

		WorldItems = new WorldItemService( Scene, Logger, Items!, Inventory, Pawns );
		Inventory.HandleDrop = WorldItems.Drop;
		Inventory.OnEquippedWeaponChanged = ( ctx, weapon ) =>
		{
			var pawn = Pawns.Get( ctx.Connection );
			if ( pawn is null || !pawn.IsValid() )
				return;

			pawn.EquippedWeaponId = weapon?.Definition ?? "";
			pawn.IsWeaponRaised = false;
		};

		Deaths = new DeathService( Logger, Config.Death, Pawns, Inventory, WorldItems, Items!, CombatHooks,
			ctx => FindSpawn( ctx.Character?.Faction ), () => RealTime.Now );
		Characters.ReviveHealth = Math.Clamp( Config.Death.RespawnHealth, 1f, 100f );
		Damage = new DamageService( Logger, CombatHooks, () => Deaths );
		Weapons = new WeaponService( Scene, Pawns, Inventory, Items!, Damage, Logger, CombatHooks, () => RealTime.Now );

		var mapId = Scene.Source?.ResourcePath ?? Scene.Name;
		WorldState = new WorldStateService( Persistence, Logger, mapId );
		await WorldState.Load();

		WorldContainers = new WorldContainerService( Scene, WorldState, Logger, Inventory, Pawns );
		Inventory.ValidateExternalAccess = WorldContainers.ValidateAccess;
		try
		{
			await WorldContainers.Load();
		}
		catch ( Exception e )
		{
			Logger.Write( "world.load_failed", $"Could not load world containers: {e.Message}" );
		}

		Characters.OnCreatedInitialize = c => c.Wallet = Math.Max( 0, Config.Economy.StartingTokens );

		Wallet = new WalletService(
			Persistence, Logger, Config.Economy, Accounts, Characters, Items!, Inventory, Pawns,
			( session, node ) => permissions.Has( session, characters.GetActive( session.Connection ), node ),
			Notify, WalletNet.SendBalance, () => RealTime.Now );

		Salaries = new SalaryService( Accounts, Characters, Factions, Pawns, Wallet, Notify );

		VendorService = new VendorService(
			Scene, WorldState, Logger, Vendors!, Items!, Accounts, Characters, Inventory, Wallet, Pawns,
			VendorHooks, () => RealTime.Now, VendorNet.SendSnapshot, VendorNet.SendClose );
		try
		{
			await VendorService.Load();
		}
		catch ( Exception e )
		{
			Logger.Write( "world.load_failed", $"Could not load world vendors: {e.Message}" );
		}

		Doors = new DoorService( Scene, WorldState, Logger, Accounts, Items!, Inventory, Pawns, DoorHooks, Notify );
		try
		{
			await Doors.Load();
		}
		catch ( Exception e )
		{
			Logger.Write( "world.load_failed", $"Could not load world doors: {e.Message}" );
		}

		StartingKits = new StartingKitService( Factions, Items!, Inventory, Logger, Notify );
		foreach ( var problem in StartingKits.Validate() )
			Logger.Write( "content.invalid", problem );

		var kits = StartingKits;
		Characters.OnLoadedAsync = async ( session, character ) =>
		{
			var ctx = Resolve( session.Connection );
			if ( ctx is not null )
			{
				await Inventory.AttachPlayer( ctx );
				Wallet.AttachPlayer( session.Connection, character );
				await kits.IssuePending( character, session.Connection );
			}
		};
		Characters.OnAssignmentChangedAsync = character =>
		{
			var online = characters.FindActiveById( character.Id );
			var connection = online is null ? null : ResolveById( online.Value.ConnectionId )?.Connection;
			return kits.IssuePending( character, connection );
		};
		Characters.OnUnloadedAsync = async ( session, character ) =>
		{
			Interaction?.Forget( session.Connection );
			VendorService?.Close( session.Connection, sendRpc: session.Connection.IsActive );
			if ( character is not null )
			{
				Salaries?.Forget( character.Id );
				Deaths?.OnCharacterUnloaded( session.Connection, character );
			}
			Wallet.DetachPlayer( session.Connection );
			await Inventory.DetachPlayer( session.Connection, character );
		};

		Interaction = new InteractionService(
			Scene, Pawns, Config.Inventory, InteractionHooks, () => RealTime.Now,
			InteractionNet.SendMenu, InteractionNet.SendCloseMenu, InteractionNet.SendProgress, InteractionNet.SendInspect );

		InventoryAdminCommands.Register( Commands, Characters, Items!, Inventory );
		EconomyCommands.Register( Commands, Characters, Wallet );
		DoorCommands.Register( Commands, Characters, Factions, Pawns, Doors );
		DeathCommands.Register( Commands, Characters, Deaths );
		ConfigCommands.Register( Commands, Config, ApplyConfigChange );

		foreach ( var hook in CommandHooks() )
		{
			try
			{
				hook.RegisterCommands( Commands );
			}
			catch ( Exception e )
			{
				Logger.Write( "content.invalid", $"Commands of {hook.GetType().Name} rejected: {e.Message}" );
			}
		}

		IsReady = true;
		Logger.Write( "server.start", $"Nexus started in {Mode} mode (persistent: {Persistence.IsDurable})",
			payload: new Dictionary<string, object?> { ["mode"] = Mode.ToString(), ["persistent"] = Persistence.IsDurable } );
	}

	/// <summary>
	/// After <c>/config set</c>: recompute the few values copied out of the config at boot.
	/// Services hold the config sections themselves, so everything else is already live.
	/// </summary>
	void ApplyConfigChange( string path )
	{
		if ( Config is not null && Characters is not null && path.StartsWith( "death.", StringComparison.OrdinalIgnoreCase ) )
			Characters.ReviveHealth = Math.Clamp( Config.Death.RespawnHealth, 1f, 100f );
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
	/// <see cref="Resolve(Connection?)"/> from a connection ID kept by a service, or null if that player left.
	/// </summary>
	public PlayerContext? ResolveById( Guid connectionId )
	{
		var session = Accounts?.Sessions.FirstOrDefault( s => s.Connection.Id == connectionId );
		return session is null || !session.Connection.IsActive ? null : Resolve( session.Connection );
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
		var json = args is null ? "" : NetJson.Serialize( args );
		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveNotification( key, json );
		}
	}

	/// <summary>
	/// Seconds between two fall samples: often enough to catch a landing, coarse enough to smooth network jitter.
	/// </summary>
	const float FallSampleSeconds = 0.05f;

	/// <summary>
	/// Feed every pawn's replicated position to <see cref="Falls"/> and hurt players who just landed too hard.
	/// Movement is client-owned (ADR 0001 §4): the host judges falls from what it sees, never from what a client says.
	/// </summary>
	void SampleFalls()
	{
		if ( Falls is null || Pawns is null || Damage is null || Config is null )
			return;

		foreach ( var pawn in Pawns.All )
		{
			var owner = pawn.Network.Owner;
			if ( owner is null )
				continue;

			// Observers fly and the dead are respawned by the host.
			var exempt = pawn.IsObserver || pawn.IsDead;
			if ( Falls.Sample( owner.Id, pawn.WorldPosition, exempt ) is not { } impact )
				continue;

			var damage = FallDamageTracker.DamageFor( impact, Config.FallDamage );
			if ( damage <= 0f || Resolve( owner ) is not { HasCharacter: true } victim )
				continue;

			Damage.Apply( victim, damage, null, "fall", new Dictionary<string, object?> { ["impactSpeed"] = MathF.Round( impact ) } );
		}
	}

	/// <summary>
	/// Feed every pawn's replicated position to <see cref="Movement"/> and report what looks like a speed or
	/// teleport cheat: log <c>anticheat.movement</c> and alert staff. Never corrects the movement (ADR 0001 §4).
	/// </summary>
	void SampleMovement()
	{
		if ( Movement is null || Pawns is null )
			return;

		foreach ( var pawn in Pawns.All )
		{
			var owner = pawn.Network.Owner;
			if ( owner is null )
				continue;

			// Observers fly, escorted prisoners are dragged and the dead are respawned by the host.
			var exempt = pawn.IsObserver || pawn.IsDead || pawn.EscortedBy != Guid.Empty;
			var violation = Movement.Sample( owner.Id, pawn.WorldPosition, exempt );
			if ( violation is null )
				continue;

			var distance = Vector3.DistanceBetween( violation.From, violation.To );
			Logger?.Write( "anticheat.movement",
				$"{owner.DisplayName}: suspicious {violation.Kind} ({violation.Speed:0} u/s, {distance:0} u in {violation.Seconds:0.00}s)",
				LogActor.FromConnection( owner ),
				payload: new Dictionary<string, object?>
				{
					["kind"] = violation.Kind,
					["speed"] = MathF.Round( violation.Speed ),
					["distance"] = MathF.Round( distance ),
					["seconds"] = MathF.Round( violation.Seconds, 2 ),
					["from"] = $"{violation.From.x:0} {violation.From.y:0} {violation.From.z:0}",
					["to"] = $"{violation.To.x:0} {violation.To.y:0} {violation.To.z:0}",
					["suppressed"] = violation.Suppressed
				} );

			NotifyStaff( AdminNet.LogsNode, "ui.admin.movement_alert", new Dictionary<string, string>
			{
				["Name"] = owner.DisplayName,
				["Kind"] = $"#ui.admin.movement_kind.{violation.Kind}",
				["Speed"] = MathF.Round( violation.Speed ).ToString( System.Globalization.CultureInfo.InvariantCulture )
			} );
		}
	}

	/// <summary>
	/// Send a localized message to every online player holding <paramref name="node"/> (staff alerts), except <paramref name="except"/>.
	/// </summary>
	public void NotifyStaff( string node, string key, Dictionary<string, string>? args = null, Connection? except = null )
	{
		if ( Accounts is null )
			return;

		foreach ( var session in Accounts.Sessions.ToList() )
		{
			var ctx = session.Connection.IsActive ? Resolve( session.Connection ) : null;
			if ( ctx is not null && ctx.Connection != except && ctx.Has( node ) )
				ctx.Notify( key, args );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveNotification( string key, string argsJson )
	{
		var data = new Dictionary<string, object>();
		if ( !string.IsNullOrEmpty( argsJson ) )
		{
			// An argument may itself be a token (a faction or rank name): translate it too.
			foreach ( var (name, value) in NetJson.Deserialize<Dictionary<string, string>>( argsJson ) ?? new() )
				data[name] = value.StartsWith( '#' ) ? Language.GetPhrase( value[1..] ) : value;
		}

		var text = Language.GetPhrase( key, data );
		Log.Info( $"[Nexus] {text}" );
		NotificationFeed.Current?.Push( text, key.StartsWith( "err.", StringComparison.Ordinal ) ? NotificationKind.Error : NotificationKind.Info );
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
		RateLimiter?.Forget( channel.Id );
		Movement?.Forget( channel.Id );
		Falls?.Forget( channel.Id );
		Weapons?.Forget( channel.Id );
		Chat?.Forget( channel.Id );
		Interaction?.Forget( channel );
		VendorService?.Forget( channel );
		_ = ClosePlayer( channel );
	}

	void Component.INetworkListener.OnBecameHost( Connection previousHost )
	{
		// Only reachable in a player-hosted lobby: the new host starts fresh, in memory.
		_ = Boot();
	}

	async Task OnPlayerActive( Connection channel )
	{
		if ( Accounts is null || Characters is null )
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

			await Characters.OpenAccount( session );

			// The player may have left while we were loading: OnDisconnected found nothing to close then.
			if ( !channel.IsActive )
			{
				await Characters.CloseAccount( session );
				return;
			}

			// No pawn until a character is picked in the menu.
			var ctx = Resolve( channel );
			if ( ctx is not null )
				CharacterNet.SendState( ctx );
		}
		catch ( Exception e )
		{
			Logger?.Write( "account.open_failed", $"Unexpected error opening {channel.SteamId}: {e.Message}", LogActor.FromConnection( channel ) );
			if ( channel.IsActive )
				channel.Kick( Language.GetPhrase( "err.account.load_failed", null ) );
		}
	}

	/// <summary>
	/// Save and unload the character (it reads the pawn position first), then the account.
	/// </summary>
	async Task ClosePlayer( Connection channel )
	{
		try
		{
			var session = Accounts?.Get( channel );
			if ( session is not null && Characters is not null )
				await Characters.CloseAccount( session );
		}
		catch ( Exception e )
		{
			Logger?.Write( "character.save_failed", $"Could not close the characters of {channel.SteamId}: {e.Message}", LogActor.FromConnection( channel ) );
		}

		Pawns?.Despawn( channel );
		if ( Accounts is not null )
			await Accounts.Close( channel );
	}
}
