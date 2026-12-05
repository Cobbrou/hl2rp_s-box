#nullable enable

using System;

namespace Nexus.Items;

/// <summary>
/// Everything an <see cref="ItemBehavior"/> receives when running an action on the host.
/// Short-lived; never store it.
/// </summary>
public sealed class ItemContext
{
	public PlayerContext Player { get; }
	public Guid InventoryId { get; }
	public ItemInstance Instance { get; }
	public ItemDefinition Definition { get; }

	/// <summary>
	/// All items currently in the same inventory (host-only view for behaviors like <c>Weapon</c> and <c>Ammo</c>).
	/// </summary>
	public IReadOnlyList<ItemInstance> SiblingItems { get; }

	/// <summary>
	/// Optional callback provided by the inventory service to create or ensure a nested inventory for a container item.
	/// </summary>
	public Func<ItemInstance, int, int, Guid>? EnsureInnerInventory { get; init; }

	/// <summary>
	/// Optional callback invoked when the player's equipped weapon changes.
	/// </summary>
	public Action<PlayerContext, ItemInstance?>? OnEquippedWeaponChanged { get; init; }

	public ItemContext(
		PlayerContext player,
		Guid inventoryId,
		ItemInstance instance,
		ItemDefinition definition,
		IReadOnlyList<ItemInstance> siblingItems )
	{
		Player = player;
		InventoryId = inventoryId;
		Instance = instance;
		Definition = definition;
		SiblingItems = siblingItems;
	}
}
