#nullable enable

using System.Text.Json;

namespace Nexus.HL2.Combine;

/// <summary>
/// Client-side state for the Combine Terminal UI (active session, operator capabilities and active unit roster).
/// </summary>
public sealed class CombineTerminalClient : Component
{
	public static CombineTerminalClient? Current => Game.ActiveScene?.Get<CombineTerminalClient>();

	public CombineTerminalSessionSnapshot? Session { get; private set; }
	public int Version { get; private set; }

	public void ApplyOpen( string json )
	{
		Session = JsonSerializer.Deserialize<CombineTerminalSessionSnapshot>( json );
		Version++;
		CombineAudio.PlayTerminalBeep( error: false );
	}

	public void ApplyUnits( string json )
	{
		if ( Session is null )
			return;

		Session.Units = JsonSerializer.Deserialize<List<CombineUnitSnapshot>>( json ) ?? new();
		Version++;
	}

	public void ApplyClose()
	{
		Session = null;
		Version++;
	}
}
