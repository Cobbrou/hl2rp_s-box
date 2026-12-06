#nullable enable

namespace Nexus.Doors;

/// <summary>
/// Extension point for the schema to override or veto door access (e.g. Combine locks in M5)
/// without modifying <c>Code/Framework/</c> (ADR 0003).
/// </summary>
public interface IDoorHooks
{
	/// <summary>
	/// Return true to force-allow, false to force-deny, or null to fall back to framework door rules.
	/// </summary>
	bool? CanOpenDoor( PlayerContext ctx, DoorComponent door ) => null;

	/// <summary>
	/// Return true to allow locking/unlocking, false to deny, or null to fall back to framework door rules.
	/// </summary>
	bool? CanToggleLock( PlayerContext ctx, DoorComponent door ) => null;
}
