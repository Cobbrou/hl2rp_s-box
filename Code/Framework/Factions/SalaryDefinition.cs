#nullable enable

namespace Nexus.Factions;

/// <summary>
/// Periodic faction salary definition (docs/04-mecaniques.md §5.2, docs/06-modele-donnees.md §5).
/// </summary>
public sealed class SalaryDefinition
{
	/// <summary>
	/// Base tokens paid each interval (0 = no salary).
	/// </summary>
	[Property] public int Amount { get; set; }

	/// <summary>
	/// Active play minutes between two salary payouts (0 = disabled).
	/// </summary>
	[Property] public int IntervalMinutes { get; set; } = 30;
}
