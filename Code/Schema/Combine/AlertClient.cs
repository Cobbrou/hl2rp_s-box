#nullable enable

namespace Nexus.HL2.Combine;

/// <summary>
/// Client-side state holder for the current city-wide <see cref="AlertLevel"/>.
/// Attached to the <see cref="NexusServer"/> object on every machine.
/// </summary>
public sealed class AlertClient : Component
{
	public static AlertClient? Current => Game.ActiveScene?.Get<AlertClient>();

	public AlertLevel Level { get; private set; } = AlertLevel.CivilStability;
	public int Version { get; private set; }

	public void Apply( AlertLevel level, bool playSound )
	{
		Level = level;
		Version++;
		if ( playSound )
			CombineAudio.PlayAlertTone( level );
	}
}
