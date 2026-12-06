#nullable enable

namespace Nexus.Items.Behaviors;

/// <summary>
/// Registers the framework's built-in item behaviors (docs/04-mecaniques.md §3.3).
/// The schema adds its own through <see cref="IItemHooks.RegisterItemBehaviors"/>.
/// </summary>
public static class DefaultItemBehaviors
{
	public static void Register( ItemBehaviorRegistry registry )
	{
		registry.Register( new ConsumableBehavior() );
		registry.Register( new WeaponBehavior() );
		registry.Register( new AmmoBehavior() );
		registry.Register( new ContainerBehavior() );
		registry.Register( new CardBehavior() );
		registry.Register( new CurrencyBehavior() );
		registry.Register( new KeyBehavior() );
		registry.Register( new ToolBehavior() );
		registry.Register( new JunkBehavior() );
	}
}
