#nullable enable

namespace Nexus.Items;

/// <summary>
/// Extension points for the schema to register custom item behaviors and veto or observe item actions.
/// Implement on a <see cref="GameObjectSystem"/> (preferred) or a scene component (docs/05-architecture.md §6).
/// </summary>
public interface IItemHooks
{
	/// <summary>
	/// Register schema-specific item behaviors (e.g. <c>RationPackage</c>, <c>Radio</c>). Called on host and clients.
	/// </summary>
	void RegisterItemBehaviors( ItemBehaviorRegistry registry ) { }

	/// <summary>
	/// Veto before an item action runs on the host. Return a localization error key to block it, or null to allow.
	/// </summary>
	string? CanExecuteItemAction( ItemContext ctx, string actionId ) => null;

	/// <summary>
	/// Notification after an item action succeeded on the host.
	/// </summary>
	void OnItemActionExecuted( ItemContext ctx, string actionId, ItemActionResult result ) { }
}
