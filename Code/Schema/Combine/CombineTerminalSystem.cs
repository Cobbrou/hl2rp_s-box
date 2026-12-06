#nullable enable

using System;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.HL2.Identity;

namespace Nexus.HL2.Combine;

/// <summary>
/// Scene system tracking open <see cref="CombineTerminal"/> sessions, validating proximity, building
/// the live Civil Protection unit roster and closing sessions when operators move away or unload.
/// </summary>
public sealed class CombineTerminalSystem : GameObjectSystem<CombineTerminalSystem>, ICharacterHooks
{
	readonly Dictionary<Guid, CombineTerminal> openSessions = new();
	bool clientComponentAdded;

	public CombineTerminalSystem( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 0, OnUpdate, "CombineTerminalSystem" );
	}

	void OnUpdate()
	{
		var server = Scene.Get<NexusServer>();
		if ( server is null )
			return;

		if ( !clientComponentAdded )
		{
			server.GameObject.GetOrAddComponent<CombineTerminalClient>();
			clientComponentAdded = true;
		}

		if ( !Networking.IsHost || !server.IsReady || openSessions.Count == 0 )
			return;

		foreach ( var (connId, terminal) in openSessions.ToList() )
		{
			var session = server.Accounts?.Sessions.FirstOrDefault( s => s.Connection.Id == connId );
			if ( session is null || !session.Connection.IsActive || !terminal.IsValid() )
			{
				openSessions.Remove( connId );
				continue;
			}

			var pawn = server.Pawns?.Get( session.Connection );
			var maxDist = MathF.Max( 135f, terminal.InteractRange ) + 40f;
			if ( pawn is null || !pawn.IsValid() || pawn.IsIncapacitated
				|| Vector3.DistanceBetween( pawn.EyePosition, terminal.WorldPosition ) > maxDist )
			{
				CloseFor( session.Connection, sendRpc: true );
			}
		}
	}

	public void OpenFor( PlayerContext ctx, CombineTerminal terminal )
	{
		openSessions[ctx.Connection.Id] = terminal;

		var unitName = ctx.Character is not null
			? ctx.Server.Characters?.DisplayName( ctx.Character ) ?? ctx.Character.Name
			: ctx.Connection.Name;

		var snapshot = new CombineTerminalSessionSnapshot
		{
			TerminalId = terminal.TerminalId,
			OperatorUnit = unitName,
			CanChangeAlert = AlertService.CanChange( ctx ),
			Units = BuildActiveUnitRoster( ctx.Server )
		};

		CombineTerminalNet.SendOpen( ctx.Connection, snapshot );

		// Pre-populate the terminal with initial citizen search results and active BOLs.
		if ( DatafileSystem.Current is { } dfSys && DatafileService.CanView( ctx ) )
		{
			DatafileNet.SendSearchResults( ctx.Connection, dfSys.Service.Search( "" ) );
			DatafileNet.SendBolList( ctx.Connection, dfSys.Service.ListActiveBols() );
		}
	}

	public void PushUnitsTo( PlayerContext ctx )
	{
		if ( !ctx.Has( "hl2.cp.terminal" ) && !DatafileService.CanView( ctx ) )
			return;

		CombineTerminalNet.SendUnits( ctx.Connection, BuildActiveUnitRoster( ctx.Server ) );
	}

	public void CloseFor( Connection connection, bool sendRpc )
	{
		openSessions.Remove( connection.Id );
		if ( sendRpc && connection.IsActive )
			CombineTerminalNet.SendClose( connection );
	}

	/// <summary>
	/// Build the live roster of active Combine units (factions tagged <c>hl2.combine</c>) with biosignal status.
	/// Host only; callers must send strictly via targeted RPC.
	/// </summary>
	public static List<CombineUnitSnapshot> BuildActiveUnitRoster( NexusServer server )
	{
		var list = new List<CombineUnitSnapshot>();
		if ( server.Characters is null || server.Factions is null )
			return list;

		foreach ( var (connId, character) in server.Characters.Active )
		{
			var faction = server.Factions.Get( character.Faction );
			if ( faction is null || !faction.HasTag( UnitNamingSystem.CombineTag ) )
				continue;

			var pawn = server.Pawns?.Get( connId );
			var biosignal = "active";
			if ( character.Health <= 0f )
				biosignal = "lost";
			else if ( pawn is not null && pawn.IsValid() && pawn.IsUnconscious )
				biosignal = "unconscious";

			list.Add( new CombineUnitSnapshot
			{
				ConnectionId = connId,
				UnitName = server.Characters.DisplayName( character ),
				Rank = (character.Rank ?? "—").ToUpperInvariant(),
				Division = string.IsNullOrWhiteSpace( character.Class ) ? "—" : character.Class.ToUpperInvariant(),
				Biosignal = biosignal
			} );
		}

		return list.OrderBy( u => u.UnitName, StringComparer.OrdinalIgnoreCase ).ToList();
	}

	void ICharacterHooks.OnCharacterUnloaded( AccountSession account, CharacterRecord character )
	{
		CloseFor( account.Connection, sendRpc: account.Connection.IsActive );
	}
}
