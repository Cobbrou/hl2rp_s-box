#nullable enable

namespace Nexus.Items;

/// <summary>
/// Base class for item behavior types (docs/04-mecaniques.md §3.3).
/// Stateless: one instance is registered per behavior name in <see cref="ItemBehaviorRegistry"/>.
/// Both host and clients query <see cref="GetActions"/> and <see cref="GetTooltipLines"/>;
/// only the host calls <see cref="OnCreated"/>, <see cref="Execute"/> and <see cref="OnRemoved"/>.
/// </summary>
public abstract class ItemBehavior
{
	/// <summary>
	/// Unique name referenced by <see cref="ItemDefinition.Behavior"/> (e.g. <c>Consumable</c>, <c>Weapon</c>).
	/// </summary>
	public abstract string Name { get; }

	/// <summary>
	/// Called on the host when a brand-new instance of this item is created.
	/// </summary>
	public virtual void OnCreated( ItemInstance instance, ItemDefinition definition ) { }

	/// <summary>
	/// Context-menu actions available for this instance right now. Must be pure (called on clients too).
	/// </summary>
	public virtual IEnumerable<ItemActionInfo> GetActions( ItemInstance instance, ItemDefinition definition )
	{
		yield break;
	}

	/// <summary>
	/// Extra localized lines shown in the inventory tooltip (label key → display value). Must be pure.
	/// </summary>
	public virtual IEnumerable<KeyValuePair<string, string>> GetTooltipLines( ItemInstance instance, ItemDefinition definition )
	{
		yield break;
	}

	/// <summary>
	/// Run a behavior action on the host.
	/// </summary>
	public virtual ItemActionResult Execute( ItemContext ctx, string actionId )
	{
		return ItemActionResult.Fail( "err.item.unknown_action" );
	}

	/// <summary>
	/// Called on the host when an instance leaves a character's inventory (dropped, moved to a container, consumed…).
	/// </summary>
	public virtual void OnRemoved( ItemContext ctx ) { }
}
