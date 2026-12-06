#nullable enable

namespace Nexus.Factions;

/// <summary>
/// A specialization inside a faction, e.g. a Civil Protection division (docs/03-factions-classes.md §1).
/// Stored inside its <see cref="FactionDefinition"/>. Its <see cref="Id"/> is unique within the faction only.
/// </summary>
public sealed class ClassDefinition
{
	/// <summary>
	/// Stable ID within the faction, e.g. <c>union</c>. Never rename a published one.
	/// </summary>
	[Property] public string Id { get; set; } = "";

	/// <summary>
	/// Localization token.
	/// </summary>
	[Property] public string DisplayName { get; set; } = "";

	/// <summary>
	/// Models this class may use instead of the faction's. Empty = the faction's models.
	/// </summary>
	[Property] public List<Model> Models { get; set; } = new();

	/// <summary>
	/// Permission nodes granted on top of the faction's.
	/// </summary>
	[Property] public List<string> Permissions { get; set; } = new();

	/// <summary>
	/// Items given once on top of the faction's starting items, the first time the character gets this class.
	/// </summary>
	[Property] public List<StartingItem> ExtraItems { get; set; } = new();
}
