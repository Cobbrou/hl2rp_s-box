#nullable enable

using System;

namespace Nexus.Items.Behaviors;

/// <summary>
/// Single-use items such as water, food bars or medical kits (docs/04-mecaniques.md §3.3).
/// Supported <see cref="ItemDefinition.BehaviorParams"/>: <c>heal</c> (health restored, capped at 100).
/// </summary>
public sealed class ConsumableBehavior : ItemBehavior
{
	public const string BehaviorName = "Consumable";
	public const string UseAction = "use";

	public override string Name => BehaviorName;

	public override IEnumerable<ItemActionInfo> GetActions( ItemInstance instance, ItemDefinition definition )
	{
		yield return new ItemActionInfo
		{
			Id = UseAction,
			LabelKey = "ui.item.action.use",
			Order = 10
		};
	}

	public override IEnumerable<KeyValuePair<string, string>> GetTooltipLines( ItemInstance instance, ItemDefinition definition )
	{
		var heal = definition.GetIntParam( "heal" );
		if ( heal > 0 )
			yield return new( "ui.item.tip.heal", $"+{heal}" );
	}

	public override ItemActionResult Execute( ItemContext ctx, string actionId )
	{
		if ( !string.Equals( actionId, UseAction, StringComparison.OrdinalIgnoreCase ) )
			return ItemActionResult.Fail( "err.item.unknown_action" );

		var character = ctx.Player.Character;
		if ( character is null )
			return ItemActionResult.Fail( "err.command.no_character" );

		var heal = ctx.Definition.GetFloatParam( "heal" );
		if ( heal > 0f )
		{
			if ( character.Health >= 100f )
				return ItemActionResult.Fail( "err.item.already_full_health" );

			character.Health = MathF.Min( 100f, character.Health + heal );
			Characters.CharacterNet.SendHealth( ctx.Player.Connection, character.Health );
		}

		return ItemActionResult.Success(
			"ui.item.consumed",
			new Dictionary<string, string> { ["Item"] = ctx.Definition.DisplayName },
			consumed: true,
			modified: true );
	}
}
