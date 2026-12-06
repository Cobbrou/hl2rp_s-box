#nullable enable

using System;
using Nexus.Characters;

namespace Nexus.Doors;

/// <summary>
/// Extension point for the schema to override or veto door access (e.g. Combine locks in M5)
/// and to react to housing changes, without modifying <c>Code/Framework/</c> (ADR 0003).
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

	/// <summary>
	/// Host only, after <paramref name="door"/> was assigned to <paramref name="character"/> and saved.
	/// <paramref name="previousCharacterIds"/> lists the characters who held it before and lost it (never the new occupant).
	/// </summary>
	void OnDoorAssigned( DoorComponent door, CharacterRecord character, IReadOnlyList<Guid> previousCharacterIds, LogActor actor ) { }

	/// <summary>
	/// Host only, after the assignment of <paramref name="door"/> was removed and saved.
	/// </summary>
	void OnDoorUnassigned( DoorComponent door, IReadOnlyList<Guid> previousCharacterIds, LogActor actor ) { }
}
