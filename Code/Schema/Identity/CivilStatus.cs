#nullable enable

namespace Nexus.HL2.Identity;

/// <summary>
/// Civic status derived from loyalty points and flags (docs/04-mecaniques.md §4.3).
/// Never persisted directly: always computed from loyalty points and flags to avoid drift.
/// </summary>
public enum CivilStatus
{
	Anticitizen,
	Suspect,
	Citizen,
	Loyalist,
	RecognizedCollaborator
}
