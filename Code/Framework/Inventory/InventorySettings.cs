#nullable enable

namespace Nexus.Inventory;

/// <summary>
/// Operator-configurable inventory and world-item settings stored in <c>config.json</c>.
/// </summary>
public sealed class InventorySettings
{
	/// <summary>
	/// Default width of a character's main inventory grid.
	/// </summary>
	public int DefaultWidth { get; set; } = 6;

	/// <summary>
	/// Default height of a character's main inventory grid.
	/// </summary>
	public int DefaultHeight { get; set; } = 4;

	/// <summary>
	/// Maximum world-unit distance for interacting with ground items or world containers (≈ 3.5 m).
	/// </summary>
	public float InteractRange { get; set; } = 140f;

	/// <summary>
	/// Maximum world-unit distance for handing an item directly to another player (≈ 3 m).
	/// </summary>
	public float GiveRange { get; set; } = 120f;

	/// <summary>
	/// Seconds before a non-persistent dropped item is cleaned up automatically (default 30 min). 0 = disabled.
	/// </summary>
	public int WorldItemLifetimeSeconds { get; set; } = 1800;
}
