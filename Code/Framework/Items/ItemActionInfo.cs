#nullable enable

namespace Nexus.Items;

/// <summary>
/// A context-menu action exposed by an <see cref="ItemBehavior"/> (e.g. use, equip, open).
/// </summary>
public sealed class ItemActionInfo
{
	/// <summary>
	/// Action identifier sent back to the host when the player clicks it.
	/// </summary>
	public string Id { get; init; } = "";

	/// <summary>
	/// Localization token for the button label (with or without leading <c>#</c>).
	/// </summary>
	public string LabelKey { get; init; } = "";

	/// <summary>
	/// Display ordering (lower first).
	/// </summary>
	public int Order { get; init; }
}
