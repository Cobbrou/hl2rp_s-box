#nullable enable

using System;
using Nexus.Items;

namespace Nexus.HL2.Items;

/// <summary>
/// Handheld radio item behavior (docs/04-mecaniques.md §2.2 &amp; §3.3):
/// stores per-instance <c>powered</c> and <c>frequency</c> values and lets players toggle power on/off.
/// Tuned via <c>/freq &lt;frequency&gt;</c> and used by <c>/r &lt;message&gt;</c>.
/// </summary>
public sealed class RadioBehavior : ItemBehavior
{
	public const string BehaviorName = "Radio";
	public const string TogglePowerAction = "toggle_power";
	public const string PoweredKey = "powered";
	public const string FrequencyKey = "frequency";
	public const string DefaultFrequency = "100.0";

	public override string Name => BehaviorName;

	public override void OnCreated( ItemInstance instance, ItemDefinition definition )
	{
		if ( !instance.Data.ContainsKey( PoweredKey ) )
			instance.SetData( PoweredKey, "true" );

		if ( !instance.Data.ContainsKey( FrequencyKey ) )
		{
			var freq = definition.GetParam( "defaultFrequency" ) ?? DefaultFrequency;
			instance.SetData( FrequencyKey, freq );
		}
	}

	public static bool IsPowered( ItemInstance instance )
	{
		return !instance.Data.ContainsKey( PoweredKey ) || instance.GetBool( PoweredKey );
	}

	public static string GetFrequency( ItemInstance instance )
	{
		return instance.GetData( FrequencyKey ) is { Length: > 0 } freq ? freq : DefaultFrequency;
	}

	public override IEnumerable<ItemActionInfo> GetActions( ItemInstance instance, ItemDefinition definition )
	{
		var on = IsPowered( instance );
		yield return new ItemActionInfo
		{
			Id = TogglePowerAction,
			LabelKey = on ? "hl2.radio.turn_off" : "hl2.radio.turn_on",
			Order = 10
		};
	}

	public override IEnumerable<KeyValuePair<string, string>> GetTooltipLines( ItemInstance instance, ItemDefinition definition )
	{
		var on = IsPowered( instance );
		yield return new( "hl2.radio.tip_power", on ? "#hl2.radio.on" : "#hl2.radio.off" );
		yield return new( "hl2.radio.tip_freq", $"{GetFrequency( instance )} MHz" );
	}

	public override ItemActionResult Execute( ItemContext ctx, string actionId )
	{
		if ( !string.Equals( actionId, TogglePowerAction, StringComparison.OrdinalIgnoreCase ) )
			return ItemActionResult.Fail( "err.item.unknown_action" );

		var next = !IsPowered( ctx.Instance );
		ctx.Instance.SetData( PoweredKey, next ? "true" : "false" );
		return ItemActionResult.Success(
			next ? "hl2.radio.turned_on" : "hl2.radio.turned_off",
			new Dictionary<string, string> { ["Freq"] = GetFrequency( ctx.Instance ) },
			modified: true );
	}
}
