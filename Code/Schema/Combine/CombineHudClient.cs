#nullable enable

using System.Text.Json;

namespace Nexus.HL2.Combine;

/// <summary>
/// Client-side state for the Civil Protection visor HUD. Populated strictly by targeted host RPCs.
/// </summary>
public sealed class CombineHudClient : Component
{
	public static CombineHudClient? Current => Game.ActiveScene?.Get<CombineHudClient>();

	public CombineHudSnapshot? Snapshot { get; private set; }
	public int Version { get; private set; }

	public void Apply( string json )
	{
		Snapshot = JsonSerializer.Deserialize<CombineHudSnapshot>( json );
		Version++;
	}

	public void Clear()
	{
		Snapshot = null;
		Version++;
	}
}
