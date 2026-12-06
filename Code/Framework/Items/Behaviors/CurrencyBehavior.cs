#nullable enable

using System;

namespace Nexus.Items.Behaviors;

/// <summary>
/// Physical stack of currency tokens carried as an inventory item (docs/04-mecaniques.md §5.1).
/// Stores the stack value in <c>Data["amount"]</c>; can be dropped, traded, stolen or deposited back into the wallet.
/// </summary>
public sealed class CurrencyBehavior : ItemBehavior
{
	public const string BehaviorName = "Currency";
	public const string DepositAction = "deposit";
	public const string AmountKey = "amount";

	public override string Name => BehaviorName;

	public override void OnCreated( ItemInstance instance, ItemDefinition definition )
	{
		if ( instance.GetInt( AmountKey ) <= 0 )
		{
			var fallback = definition.GetIntParam( "defaultAmount", 1 );
			instance.SetData( AmountKey, Math.Max( 1, fallback ).ToString() );
		}
	}

	public override IEnumerable<ItemActionInfo> GetActions( ItemInstance instance, ItemDefinition definition )
	{
		yield return new ItemActionInfo
		{
			Id = DepositAction,
			LabelKey = "ui.item.action.deposit",
			Order = 10
		};
	}

	public override IEnumerable<KeyValuePair<string, string>> GetTooltipLines( ItemInstance instance, ItemDefinition definition )
	{
		var amount = instance.GetInt( AmountKey );
		if ( amount > 0 )
			yield return new( "ui.item.tip.amount", amount.ToString() );
	}

	public override ItemActionResult Execute( ItemContext ctx, string actionId )
	{
		if ( !string.Equals( actionId, DepositAction, StringComparison.OrdinalIgnoreCase ) )
			return ItemActionResult.Fail( "err.item.unknown_action" );

		var amount = ctx.Instance.GetInt( AmountKey );
		if ( amount <= 0 )
			return ItemActionResult.Fail( "err.economy.bad_amount" );

		var wallet = ctx.Player.Server.Wallet;
		if ( wallet is null )
			return ItemActionResult.Fail( "err.generic" );

		var result = wallet.TryDepositFromItem( ctx.Player, amount, ctx.Instance.Id );
		if ( !result.Ok )
			return ItemActionResult.Fail( result.MessageKey ?? "err.generic", result.Args );

		return ItemActionResult.Success( "ui.economy.deposited", new Dictionary<string, string>
		{
			["Amount"] = amount.ToString()
		}, consumed: true );
	}
}
