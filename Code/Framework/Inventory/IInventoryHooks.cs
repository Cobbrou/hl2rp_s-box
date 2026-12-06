#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Items;

namespace Nexus.Inventory;

/// <summary>
/// Extension points for the schema to observe or veto inventory operations (docs/05-architecture.md §6).
/// Implement on a <see cref="GameObjectSystem"/> (preferred) or a scene component.
/// </summary>
public interface IInventoryHooks
{
	/// <summary>
	/// Called on the host right after a character's primary inventory is loaded and attached to their session.
	/// Suitable for granting schema-specific starter items once (e.g. a citizen's CID card).
	/// </summary>
	Task OnPrimaryInventoryAttached( PlayerContext ctx, InventoryRecord inventory ) => Task.CompletedTask;

	/// <summary>
	/// Veto moving an item from one inventory/slot to another. Return an error localization key to block, or null to allow.
	/// </summary>
	string? CanMoveItem( PlayerContext ctx, ItemInstance item, InventoryRecord from, InventoryRecord to ) => null;

	/// <summary>
	/// Notification after an item moved between two different inventories (or was given to another player).
	/// </summary>
	void OnItemTransferred( PlayerContext ctx, ItemInstance item, Guid fromInventoryId, Guid toInventoryId ) { }
}
