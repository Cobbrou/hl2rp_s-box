#nullable enable

using System;

namespace Nexus.Items.Behaviors;

/// <summary>
/// Bags, cases and other portable items holding a nested inventory (docs/04-mecaniques.md §3.3, docs/06-modele-donnees.md §3).
/// Supported <see cref="ItemDefinition.BehaviorParams"/>: <c>width</c> (default 4), <c>height</c> (default 3).
/// </summary>
public sealed class ContainerBehavior : ItemBehavior
{
	public const string BehaviorName = "Container";
	public const string OpenAction = "open";
	public const string InnerInventoryKey = "innerInventoryId";

	public const int DefaultWidth = 4;
	public const int DefaultHeight = 3;

	public override string Name => BehaviorName;

	public override IEnumerable<ItemActionInfo> GetActions( ItemInstance instance, ItemDefinition definition )
	{
		yield return new ItemActionInfo
		{
			Id = OpenAction,
			LabelKey = "ui.item.action.open",
			Order = 10
		};
	}

	public override IEnumerable<KeyValuePair<string, string>> GetTooltipLines( ItemInstance instance, ItemDefinition definition )
	{
		var width = Math.Max( 1, definition.GetIntParam( "width", DefaultWidth ) );
		var height = Math.Max( 1, definition.GetIntParam( "height", DefaultHeight ) );
		yield return new( "ui.item.tip.capacity", $"{width} × {height}" );
	}

	public override ItemActionResult Execute( ItemContext ctx, string actionId )
	{
		if ( !string.Equals( actionId, OpenAction, StringComparison.OrdinalIgnoreCase ) )
			return ItemActionResult.Fail( "err.item.unknown_action" );

		if ( ctx.EnsureInnerInventory is null )
			return ItemActionResult.Fail( "err.generic" );

		var width = Math.Max( 1, ctx.Definition.GetIntParam( "width", DefaultWidth ) );
		var height = Math.Max( 1, ctx.Definition.GetIntParam( "height", DefaultHeight ) );
		var innerId = ctx.EnsureInnerInventory( ctx.Instance, width, height );

		return ItemActionResult.Success( modified: true, openInventoryId: innerId );
	}
}
