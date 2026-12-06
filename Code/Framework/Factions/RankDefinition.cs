#nullable enable

namespace Nexus.Factions;

/// <summary>
/// An ordered level of a faction's hierarchy (docs/03-factions-classes.md §1). Stored inside its
/// <see cref="FactionDefinition"/>. Its <see cref="Id"/> is unique within the faction only.
/// </summary>
public sealed class RankDefinition
{
	/// <summary>
	/// Stable ID within the faction, e.g. <c>i4</c>. Never rename a published one.
	/// </summary>
	[Property] public string Id { get; set; } = "";

	/// <summary>
	/// Localization token.
	/// </summary>
	[Property] public string DisplayName { get; set; } = "";

	/// <summary>
	/// Higher is more senior. Ranks are compared by order, never by name.
	/// </summary>
	[Property] public int Order { get; set; }

	/// <summary>
	/// Permission nodes granted on top of the faction's and the class's. Not inherited from lower ranks:
	/// list everything the rank needs, or use wildcards.
	/// </summary>
	[Property] public List<string> Permissions { get; set; } = new();

	/// <summary>
	/// Members of this rank may promote others up to this order (inclusive). -1 = may not promote.
	/// </summary>
	[Property] public int CanPromoteUpToOrder { get; set; } = -1;

	/// <summary>
	/// Optional salary amount overriding the faction's base salary (-1 = inherit faction salary).
	/// </summary>
	[Property] public int SalaryOverride { get; set; } = -1;
}
