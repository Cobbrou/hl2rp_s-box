#nullable enable

namespace Nexus.Items.Behaviors;

/// <summary>
/// Contextual utility items used against world entities or players (handcuffs, lockpicks, repair tools…)
/// (docs/04-mecaniques.md §3.3). Behavior params: <c>toolType</c>.
/// </summary>
public sealed class ToolBehavior : ItemBehavior
{
	public const string BehaviorName = "Tool";

	public override string Name => BehaviorName;

	public override IEnumerable<KeyValuePair<string, string>> GetTooltipLines( ItemInstance instance, ItemDefinition definition )
	{
		var toolType = definition.GetParam( "toolType" );
		if ( !string.IsNullOrEmpty( toolType ) )
			yield return new( "ui.item.tip.tool", $"#ui.item.tool.{toolType}" );
	}
}
