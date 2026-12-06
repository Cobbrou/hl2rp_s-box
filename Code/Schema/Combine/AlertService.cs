#nullable enable

using System;
using System.Threading.Tasks;

namespace Nexus.HL2.Combine;

/// <summary>
/// Host-only domain service managing the city's <see cref="AlertLevel"/>, persisted in
/// <c>WorldState.Data["hl2.alertLevel"]</c> (docs/04-mecaniques.md §4.7, docs/06-modele-donnees.md §8).
/// </summary>
public sealed class AlertService
{
	public const string WorldStateKey = "hl2.alertLevel";
	public const string SetPermission = "hl2.cp.alert.set";
	public const string AdminFallbackPermission = "nexus.admin.event";

	public AlertLevel CurrentLevel { get; private set; } = AlertLevel.CivilStability;

	/// <summary>
	/// Instance callback fired on the host whenever the alert level changes (used by Combine HUD &amp; Forcefields).
	/// </summary>
	public event Action<AlertLevel, AlertLevel, string>? OnAlertChanged;

	public void LoadFromWorldState( NexusServer server )
	{
		if ( server.WorldState?.State.Data.TryGetValue( WorldStateKey, out var raw ) == true
			&& AlertLevelInfo.TryParse( raw, out var parsed ) )
		{
			CurrentLevel = parsed;
		}
		else
		{
			CurrentLevel = AlertLevel.CivilStability;
		}
	}

	public static bool CanChange( PlayerContext ctx )
	{
		return ctx.Has( SetPermission ) || ctx.Has( AdminFallbackPermission );
	}

	public async Task<string?> TrySetLevel( PlayerContext actor, AlertLevel newLevel )
	{
		if ( !CanChange( actor ) )
			return "err.command.no_permission";

		var previous = CurrentLevel;
		if ( previous == newLevel )
			return "err.hl2.alert_same";

		CurrentLevel = newLevel;
		if ( actor.Server.WorldState is { } worldState )
		{
			worldState.State.Data[WorldStateKey] = AlertLevelInfo.ToId( newLevel );
			await worldState.SaveNow();
		}

		var issuerName = actor.Character is not null
			? actor.Server.Characters?.DisplayName( actor.Character ) ?? actor.Character.Name
			: actor.Connection.Name;

		actor.Server.Logger?.Write( "hl2.alert.changed",
			$"{issuerName} changed urban alert level from {AlertLevelInfo.ToId( previous )} to {AlertLevelInfo.ToId( newLevel )}",
			actor.Actor,
			payload: new Dictionary<string, object?>
			{
				["from"] = AlertLevelInfo.ToId( previous ),
				["to"] = AlertLevelInfo.ToId( newLevel )
			} );

		AlertNet.Broadcast( newLevel, playSound: true );

		// City-wide localized notification to every active player.
		if ( actor.Server.Accounts is not null )
		{
			var args = new Dictionary<string, string>
			{
				["Level"] = "#" + AlertLevelInfo.LabelKey( newLevel )
			};
			foreach ( var session in actor.Server.Accounts.Sessions )
			{
				if ( session.Connection.IsActive )
					actor.Server.Notify( session.Connection, "hl2.alert.announced", args );
			}
		}

		OnAlertChanged?.Invoke( previous, newLevel, issuerName );
		return null;
	}
}
