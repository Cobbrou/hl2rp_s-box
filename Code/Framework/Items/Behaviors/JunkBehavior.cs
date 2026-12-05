#nullable enable

namespace Nexus.Items.Behaviors;

/// <summary>
/// Passive items such as scrap, crafting materials or trade goods (docs/04-mecaniques.md §3.3).
/// </summary>
public sealed class JunkBehavior : ItemBehavior
{
	public const string BehaviorName = "Junk";

	public override string Name => BehaviorName;
}
