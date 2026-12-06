#nullable enable

using System;
using Nexus.HL2.Items;
using Nexus.Items;

namespace Nexus.HL2.Rations;

/// <summary>
/// Scene system wiring HL2 ration mechanics into the framework without modifying <c>Code/Framework/</c>:
/// registers <see cref="RationPackageBehavior"/> and delivers ration contents once a package is consumed.
/// </summary>
public sealed class RationSystem : GameObjectSystem<RationSystem>, IItemHooks
{
	public RationService Rations { get; } = new();

	public RationSystem( Scene scene ) : base( scene )
	{
	}

	void IItemHooks.RegisterItemBehaviors( ItemBehaviorRegistry registry )
	{
		registry.Register( new RationPackageBehavior() );
	}

	void IItemHooks.OnItemActionExecuted( ItemContext ctx, string actionId, ItemActionResult result )
	{
		if ( !result.Ok )
			return;

		if ( !string.Equals( actionId, RationPackageBehavior.OpenAction, StringComparison.OrdinalIgnoreCase ) )
			return;

		if ( !string.Equals( ctx.Definition.Behavior, RationPackageBehavior.BehaviorName, StringComparison.OrdinalIgnoreCase ) )
			return;

		_ = Rations.DeliverContents( ctx.Player, ctx.Definition, ctx.Instance );
	}
}
