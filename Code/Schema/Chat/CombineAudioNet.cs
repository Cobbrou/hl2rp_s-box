#nullable enable

using Nexus.HL2.Combine;

namespace Nexus.HL2.Chat;

/// <summary>
/// Targeted and broadcast host→client audio cue dispatcher for Combine communications and alerts.
/// </summary>
public static class CombineAudioNet
{
	public const string RadioClick = "radio";
	public const string DispatchChime = "dispatch";
	public const string RequestBeep = "request";
	public const string BiosignalLoss = "biosignal_loss";
	public const string TamperAlarm = "tamper";

	public static void Broadcast( string cue )
	{
		ReceiveAudioCue( cue );
	}

	public static void SendTo( Connection connection, string cue )
	{
		if ( !connection.IsActive )
			return;

		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveAudioCue( cue );
		}
	}

	public static void SendToMany( IEnumerable<Connection> connections, string cue )
	{
		var list = connections.Where( c => c.IsActive ).ToList();
		if ( list.Count == 0 )
			return;

		using ( Rpc.FilterInclude( list ) )
		{
			ReceiveAudioCue( cue );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveAudioCue( string cue )
	{
		switch ( cue )
		{
			case RadioClick:
				CombineAudio.PlayRadioClick();
				break;
			case DispatchChime:
				CombineAudio.PlayDispatchChime();
				break;
			case RequestBeep:
				CombineAudio.PlayTerminalBeep( error: false );
				break;
			case BiosignalLoss:
				CombineAudio.PlayBiosignalLoss();
				break;
			case TamperAlarm:
				CombineAudio.PlayTamperAlarm();
				break;
		}
	}
}
