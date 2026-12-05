#nullable enable

using System;

namespace Nexus.Items.Behaviors;

/// <summary>
/// Equippable weapons with per-instance ammo state (docs/04-mecaniques.md §3.3).
/// Supported <see cref="ItemDefinition.BehaviorParams"/>: <c>ammoType</c>, <c>clipSize</c>, <c>holdType</c> (<c>pistol</c>, <c>rifle</c>, <c>melee</c>).
/// </summary>
public sealed class WeaponBehavior : ItemBehavior
{
	public const string BehaviorName = "Weapon";
	public const string EquipAction = "equip";
	public const string UnequipAction = "unequip";
	public const string EquippedKey = "equipped";
	public const string AmmoKey = "ammo";

	public override string Name => BehaviorName;

	public override void OnCreated( ItemInstance instance, ItemDefinition definition )
	{
		var clipSize = definition.GetIntParam( "clipSize" );
		if ( clipSize > 0 && !instance.Data.ContainsKey( AmmoKey ) )
			instance.SetData( AmmoKey, clipSize.ToString() );
	}

	public override IEnumerable<ItemActionInfo> GetActions( ItemInstance instance, ItemDefinition definition )
	{
		var equipped = instance.GetBool( EquippedKey );
		yield return new ItemActionInfo
		{
			Id = equipped ? UnequipAction : EquipAction,
			LabelKey = equipped ? "ui.item.action.unequip" : "ui.item.action.equip",
			Order = 10
		};
	}

	public override IEnumerable<KeyValuePair<string, string>> GetTooltipLines( ItemInstance instance, ItemDefinition definition )
	{
		if ( instance.GetBool( EquippedKey ) )
			yield return new( "ui.item.tip.state", "#ui.item.state.equipped" );

		var clipSize = definition.GetIntParam( "clipSize" );
		if ( clipSize > 0 )
		{
			var ammo = instance.GetInt( AmmoKey );
			var ammoType = definition.GetParam( "ammoType" );
			var value = string.IsNullOrEmpty( ammoType ) ? $"{ammo} / {clipSize}" : $"{ammo} / {clipSize} ({ammoType})";
			yield return new( "ui.item.tip.ammo", value );
		}
	}

	public override ItemActionResult Execute( ItemContext ctx, string actionId )
	{
		if ( string.Equals( actionId, EquipAction, StringComparison.OrdinalIgnoreCase ) )
		{
			if ( ctx.Instance.GetBool( EquippedKey ) )
				return ItemActionResult.Fail( "err.item.already_equipped" );

			// Only one weapon equipped at a time inside the same inventory.
			foreach ( var other in ctx.SiblingItems )
			{
				if ( other.Id != ctx.Instance.Id && other.GetBool( EquippedKey ) )
					other.RemoveData( EquippedKey );
			}

			ctx.Instance.SetData( EquippedKey, "true" );
			ctx.OnEquippedWeaponChanged?.Invoke( ctx.Player, ctx.Instance );

			return ItemActionResult.Success(
				"ui.item.equipped",
				new Dictionary<string, string> { ["Item"] = ctx.Definition.DisplayName },
				modified: true );
		}

		if ( string.Equals( actionId, UnequipAction, StringComparison.OrdinalIgnoreCase ) )
		{
			if ( !ctx.Instance.GetBool( EquippedKey ) )
				return ItemActionResult.Fail( "err.item.not_equipped" );

			ctx.Instance.RemoveData( EquippedKey );
			ctx.OnEquippedWeaponChanged?.Invoke( ctx.Player, null );

			return ItemActionResult.Success(
				"ui.item.unequipped",
				new Dictionary<string, string> { ["Item"] = ctx.Definition.DisplayName },
				modified: true );
		}

		return ItemActionResult.Fail( "err.item.unknown_action" );
	}

	public override void OnRemoved( ItemContext ctx )
	{
		if ( !ctx.Instance.GetBool( EquippedKey ) )
			return;

		ctx.Instance.RemoveData( EquippedKey );
		ctx.OnEquippedWeaponChanged?.Invoke( ctx.Player, null );
	}
}
