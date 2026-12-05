#nullable enable

using System;

namespace Nexus.Items.Behaviors;

/// <summary>
/// Ammunition boxes or magazines that reload a matching <see cref="WeaponBehavior"/> item (docs/04-mecaniques.md §3.3).
/// Supported <see cref="ItemDefinition.BehaviorParams"/>: <c>ammoType</c> (e.g. <c>9mm</c>), <c>amount</c> (rounds per unit).
/// </summary>
public sealed class AmmoBehavior : ItemBehavior
{
	public const string BehaviorName = "Ammo";
	public const string ReloadAction = "reload";

	public override string Name => BehaviorName;

	public override IEnumerable<ItemActionInfo> GetActions( ItemInstance instance, ItemDefinition definition )
	{
		yield return new ItemActionInfo
		{
			Id = ReloadAction,
			LabelKey = "ui.item.action.reload",
			Order = 10
		};
	}

	public override IEnumerable<KeyValuePair<string, string>> GetTooltipLines( ItemInstance instance, ItemDefinition definition )
	{
		var ammoType = definition.GetParam( "ammoType" );
		if ( !string.IsNullOrEmpty( ammoType ) )
			yield return new( "ui.item.tip.ammo_type", ammoType );

		var amount = definition.GetIntParam( "amount" );
		if ( amount > 0 )
			yield return new( "ui.item.tip.rounds", amount.ToString() );
	}

	public override ItemActionResult Execute( ItemContext ctx, string actionId )
	{
		if ( !string.Equals( actionId, ReloadAction, StringComparison.OrdinalIgnoreCase ) )
			return ItemActionResult.Fail( "err.item.unknown_action" );

		var ammoType = ctx.Definition.GetParam( "ammoType" );
		var amount = Math.Max( 1, ctx.Definition.GetIntParam( "amount", 1 ) );
		var registry = ctx.Player.Server.Items;
		if ( string.IsNullOrEmpty( ammoType ) || registry is null )
			return ItemActionResult.Fail( "err.item.no_matching_weapon" );

		// Prefer the currently equipped matching weapon; otherwise pick any matching weapon needing rounds.
		ItemInstance? target = null;
		ItemDefinition? targetDef = null;

		foreach ( var sibling in ctx.SiblingItems )
		{
			if ( sibling.Id == ctx.Instance.Id )
				continue;

			var def = registry.Get( sibling.Definition );
			if ( def is null || !string.Equals( def.Behavior, WeaponBehavior.BehaviorName, StringComparison.OrdinalIgnoreCase ) )
				continue;

			if ( !string.Equals( def.GetParam( "ammoType" ), ammoType, StringComparison.OrdinalIgnoreCase ) )
				continue;

			var clipSize = def.GetIntParam( "clipSize" );
			if ( clipSize <= 0 || sibling.GetInt( WeaponBehavior.AmmoKey ) >= clipSize )
				continue;

			if ( sibling.GetBool( WeaponBehavior.EquippedKey ) )
			{
				target = sibling;
				targetDef = def;
				break;
			}

			target ??= sibling;
			targetDef ??= def;
		}

		if ( target is null || targetDef is null )
			return ItemActionResult.Fail( "err.item.no_matching_weapon" );

		var maxClip = targetDef.GetIntParam( "clipSize" );
		var current = target.GetInt( WeaponBehavior.AmmoKey );
		var added = Math.Min( amount, maxClip - current );
		target.SetData( WeaponBehavior.AmmoKey, (current + added).ToString() );

		return ItemActionResult.Success(
			"ui.item.reloaded",
			new Dictionary<string, string>
			{
				["Weapon"] = targetDef.DisplayName,
				["Ammo"] = (current + added).ToString(),
				["Max"] = maxClip.ToString()
			},
			consumed: true,
			modified: true );
	}
}
