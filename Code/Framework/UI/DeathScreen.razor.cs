#nullable enable

using System;
using Nexus.Characters;
using Nexus.Player;

namespace Nexus.UI;

/// <summary>
/// Full-screen death overlay (docs/04-mecaniques.md §1.3, docs/07-ui-ux.md): NLR reminder, respawn countdown,
/// then "press Jump to respawn". The host re-checks the delay (<see cref="DeathNet.RequestRespawn"/>).
/// Shown while the local pawn is dead (<see cref="NexusPawn.IsDead"/>).
/// </summary>
[Title( "Death Screen" ), Category( "Nexus" ), Icon( "skull" )]
public sealed partial class DeathScreen
{
	bool Visible { get; set; }
	bool CanRespawn { get; set; }
	int SecondsLeft { get; set; }
	int AutoSecondsLeft { get; set; }
	TimeSince sinceRequest = 10f;

	string WaitText => Phrase( "ui.death.wait", SecondsLeft );
	string ReadyText => Phrase( "ui.death.ready", 0, Input.GetButtonOrigin( "Jump" ) ?? "Space" );
	string AutoText => AutoSecondsLeft > 0 ? Phrase( "ui.death.auto", AutoSecondsLeft ) : "";

	protected override void OnUpdate()
	{
		var death = DeathClient.Current;
		var pawn = FindLocalPawn();
		Visible = CharacterClient.Current is { InMenu: false } && pawn is not null && pawn.IsDead;
		if ( !Visible || death is null )
			return;

		var waiting = death.IsDead ? MathF.Max( 0f, death.UntilRespawnAllowed.Relative ) : 0f;
		SecondsLeft = (int)MathF.Ceiling( waiting );
		CanRespawn = SecondsLeft <= 0;
		AutoSecondsLeft = death.IsDead && death.HasAutoRespawn ? (int)MathF.Ceiling( MathF.Max( 0f, death.UntilAutoRespawn.Relative ) ) : 0;

		if ( CanRespawn && !Chatbox.IsAnyOpen && Input.Pressed( "Jump" ) && sinceRequest > 1f )
		{
			sinceRequest = 0;
			DeathNet.RequestRespawn();
		}
	}

	static NexusPawn? FindLocalPawn()
	{
		var local = Connection.Local;
		return local is null ? null : Game.ActiveScene?.GetAll<NexusPawn>().FirstOrDefault( p => p.Network.OwnerId == local.Id );
	}

	static string Phrase( string key, int seconds, string? button = null )
	{
		var data = new Dictionary<string, object> { ["Seconds"] = seconds.ToString() };
		if ( button is not null )
			data["Key"] = button.ToUpperInvariant();
		return Language.GetPhrase( key, data );
	}

	protected override int BuildHash() => HashCode.Combine( Visible, CanRespawn, SecondsLeft, AutoSecondsLeft );
}
