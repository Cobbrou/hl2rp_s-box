#nullable enable

using System;
using Nexus.Items;

namespace Nexus.HL2.Items;

/// <summary>
/// Sealed Combine ration package (docs/04-mecaniques.md §3.3, §4.4).
/// Opening consumes the package; <see cref="Rations.RationSystem"/> then delivers the configured items
/// and tokens into the freed inventory slots.
/// </summary>
public sealed class RationPackageBehavior : ItemBehavior
{
	public const string BehaviorName = "RationPackage";
	public const string OpenAction = "open_ration";

	public const string ItemsParam = "items";
	public const string TokensParam = "tokens";
	public const string TierParam = "tier";

	public const string TokensDataKey = "tokens";
	public const string StatusDataKey = "status";

	public override string Name => BehaviorName;

	public override IEnumerable<ItemActionInfo> GetActions( ItemInstance instance, ItemDefinition definition )
	{
		yield return new ItemActionInfo
		{
			Id = OpenAction,
			LabelKey = "hl2.ration.open",
			Order = 10
		};
	}

	public override IEnumerable<KeyValuePair<string, string>> GetTooltipLines( ItemInstance instance, ItemDefinition definition )
	{
		var tier = instance.GetData( StatusDataKey ) ?? definition.GetParam( TierParam );
		if ( !string.IsNullOrEmpty( tier ) )
			yield return new( "hl2.ration.tip_tier", tier );

		var tokens = ResolveTokens( instance, definition );
		if ( tokens > 0 )
			yield return new( "hl2.ration.tip_tokens", tokens.ToString() );
	}

	public override ItemActionResult Execute( ItemContext ctx, string actionId )
	{
		if ( !string.Equals( actionId, OpenAction, StringComparison.OrdinalIgnoreCase ) )
			return ItemActionResult.Fail( "err.item.unknown_action" );

		return ItemActionResult.Success( "hl2.ration.opened", consumed: true );
	}

	public static int ResolveTokens( ItemInstance instance, ItemDefinition definition )
	{
		var overrideTokens = instance.GetInt( TokensDataKey, -1 );
		return overrideTokens >= 0 ? overrideTokens : Math.Max( 0, definition.GetIntParam( TokensParam ) );
	}

	/// <summary>
	/// Parse <c>BehaviorParams["items"]</c> formatted as <c>itemId[:qty],itemId[:qty]</c>.
	/// </summary>
	public static List<(string ItemId, int Quantity)> ParseItems( ItemDefinition definition )
	{
		var result = new List<(string, int)>();
		var raw = definition.GetParam( ItemsParam );
		if ( string.IsNullOrWhiteSpace( raw ) )
			return result;

		foreach ( var entry in raw.Split( ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) )
		{
			var parts = entry.Split( ':', StringSplitOptions.TrimEntries );
			var id = parts[0];
			if ( string.IsNullOrWhiteSpace( id ) )
				continue;

			var qty = parts.Length > 1 && int.TryParse( parts[1], out var parsed ) && parsed > 0 ? parsed : 1;
			result.Add( (id, qty) );
		}

		return result;
	}
}
