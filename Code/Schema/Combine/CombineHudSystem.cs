#nullable enable

using System;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.HL2.Chat;
using Nexus.HL2.Identity;
using Nexus.Player;

namespace Nexus.HL2.Combine;

/// <summary>
/// Scene system driving the Civil Protection visor HUD and biosignal loss alerts
/// (docs/04-mecaniques.md §4.6, docs/07-ui-ux.md §1).
/// Strictly host-authoritative: only characters holding <c>hl2.cp.hud</c> receive HUD snapshots via targeted RPC.
/// </summary>
public sealed class CombineHudSystem : GameObjectSystem<CombineHudSystem>, ICharacterHooks, ICombatHooks
{
	public const string HudPermission = "hl2.cp.hud";
	const int MaxFeedEntries = 10;
	const float PeriodicSyncSeconds = 2.5f;

	readonly List<CombineFeedEntry> feed = new();
	bool clientComponentAdded;
	bool eventsWired;
	bool dirty;
	TimeSince sinceLastSync;

	public CombineHudSystem( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 0, OnUpdate, "CombineHudSystem" );
	}

	void OnUpdate()
	{
		var server = Scene.Get<NexusServer>();
		if ( server is null )
			return;

		if ( !clientComponentAdded )
		{
			server.GameObject.GetOrAddComponent<CombineHudClient>();
			clientComponentAdded = true;
		}

		if ( !Networking.IsHost || !server.IsReady )
			return;

		if ( !eventsWired )
		{
			WireEvents();
			eventsWired = true;
		}

		if ( dirty || sinceLastSync >= PeriodicSyncSeconds )
		{
			dirty = false;
			sinceLastSync = 0;
			PushToAllAuthorized( server );
		}
	}

	void WireEvents()
	{
		if ( CombineChatSystem.Current is { } chatSys )
		{
			chatSys.OnRequestReceived += ( sender, text, pos ) =>
			{
				PushAlert( "request", "hl2.visor.feed.request_title", null, new() { ["Sender"] = sender }, pos, rawDetail: text );
			};
		}

		if ( AlertSystem.Current is { } alertSys )
		{
			alertSys.Service.OnAlertChanged += ( _, next, issuer ) =>
			{
				PushAlert( "alert", "hl2.visor.feed.alert_title", "hl2.visor.feed.alert_detail",
					new() { ["Level"] = "#" + AlertLevelInfo.LabelKey( next ), ["Issuer"] = issuer }, worldPos: null );
			};
		}
	}

	/// <summary>
	/// Push a new tactical entry into the Combine visor feed and immediately replicate to authorized units.
	/// Title and detail are localization keys translated on each client with <paramref name="args"/>
	/// (an argument starting with <c>#</c> is itself a key); <paramref name="rawDetail"/> is shown untranslated.
	/// </summary>
	public void PushAlert( string kind, string titleKey, string? detailKey, Dictionary<string, string>? args, Vector3? worldPos,
		string? rawDetail = null )
	{
		if ( !Networking.IsHost )
			return;

		feed.Add( new CombineFeedEntry
		{
			Kind = kind,
			TitleKey = titleKey,
			DetailKey = detailKey ?? "",
			Detail = rawDetail ?? "",
			Args = args ?? new(),
			TimeUtc = DateTime.UtcNow.ToString( "HH:mm:ss" ),
			HasPosition = worldPos.HasValue,
			X = worldPos?.x ?? 0f,
			Y = worldPos?.y ?? 0f,
			Z = worldPos?.z ?? 0f
		} );

		while ( feed.Count > MaxFeedEntries )
			feed.RemoveAt( 0 );

		dirty = true;
	}

	void ICombatHooks.OnCharacterDowned( PlayerContext? attacker, PlayerContext victim, string reason )
	{
		if ( !victim.HasCharacter || victim.Character is null )
			return;

		var server = victim.Server;
		var faction = server.Factions?.Get( victim.Character.Faction );
		if ( faction is null || !faction.HasTag( UnitNamingSystem.CombineTag ) )
			return;

		var unitName = server.Characters?.DisplayName( victim.Character ) ?? victim.Character.Name;
		var pawn = server.Pawns?.Get( victim.Connection );
		var pos = pawn is not null && pawn.IsValid() ? pawn.WorldPosition : Vector3.Zero;
		var isUnconscious = string.Equals( reason, "unconscious", StringComparison.OrdinalIgnoreCase );

		var state = isUnconscious ? "weak" : "lost";
		PushAlert( "biosignal", $"hl2.visor.feed.bio_{state}_title", $"hl2.visor.feed.bio_{state}_detail",
			new() { ["Unit"] = unitName }, pos );

		server.Logger?.Write( $"hl2.biosignal.{state}",
			$"Biosignal {state} for {unitName} at ({pos.x:0}, {pos.y:0}, {pos.z:0})",
			victim.Actor,
			payload: new Dictionary<string, object?> { ["unit"] = unitName, ["reason"] = reason, ["x"] = pos.x, ["y"] = pos.y, ["z"] = pos.z } );

		// Alert only authorized CP units via targeted audio cue and toast.
		var authorized = GetAuthorizedConnections( server );
		CombineAudioNet.SendToMany( authorized, CombineAudioNet.BiosignalLoss );
		foreach ( var conn in authorized )
		{
			if ( conn != victim.Connection )
			{
				server.Notify( conn, isUnconscious ? "hl2.biosignal.alert_weak" : "hl2.biosignal.alert_lost",
					new Dictionary<string, string> { ["Unit"] = unitName } );
			}
		}
	}

	void ICharacterHooks.OnCharacterLoaded( AccountSession account, CharacterRecord character )
	{
		dirty = true;
	}

	void ICharacterHooks.OnCharacterUnloaded( AccountSession account, CharacterRecord character )
	{
		CombineHudNet.SendClear( account.Connection );
		dirty = true;
	}

	void ICharacterHooks.OnCharacterFactionChanged( AccountSession account, CharacterRecord character, string previousFaction )
	{
		dirty = true;
	}

	void ICharacterHooks.OnCharacterRankChanged( CharacterRecord character, string? previousRank )
	{
		dirty = true;
	}

	void ICharacterHooks.OnCharacterClassChanged( CharacterRecord character, string? previousClass )
	{
		dirty = true;
	}

	void PushToAllAuthorized( NexusServer server )
	{
		if ( server.Accounts is null )
			return;

		var units = CombineTerminalSystem.BuildActiveUnitRoster( server );
		var bolCount = DatafileSystem.Current?.Service.ListActiveBols().Count ?? 0;

		foreach ( var session in server.Accounts.Sessions )
		{
			if ( !session.Connection.IsActive )
				continue;

			var ctx = server.Resolve( session.Connection );
			if ( ctx is null || !ctx.HasCharacter || !ctx.Has( HudPermission ) )
			{
				CombineHudNet.SendClear( session.Connection );
				continue;
			}

			var freq = CombineChatSystem.GetActiveFrequency( ctx );
			var snapshot = new CombineHudSnapshot
			{
				Enabled = true,
				UnitName = server.Characters?.DisplayName( ctx.Character! ) ?? ctx.Character!.Name,
				RadioFrequency = freq is not null ? CombineChatSystem.FormatFreqDisplay( freq ) : "OFF",
				ActiveBolCount = bolCount,
				Units = units,
				Feed = new List<CombineFeedEntry>( feed )
			};

			CombineHudNet.SendSnapshot( session.Connection, snapshot );
		}
	}

	static List<Connection> GetAuthorizedConnections( NexusServer server )
	{
		var list = new List<Connection>();
		if ( server.Accounts is null )
			return list;

		foreach ( var session in server.Accounts.Sessions )
		{
			if ( !session.Connection.IsActive )
				continue;

			var ctx = server.Resolve( session.Connection );
			if ( ctx is not null && ctx.HasCharacter && ctx.Has( HudPermission ) )
				list.Add( session.Connection );
		}
		return list;
	}
}
