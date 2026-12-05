#nullable enable

using System;
using Nexus.Player;

namespace Nexus.Items.Behaviors;

/// <summary>
/// Identification cards, badges and licences (docs/04-mecaniques.md §3.3).
/// Reads optional instance data keys (<c>number</c>, <c>name</c>, <c>issuedAt</c>) for display and showing to another player.
/// </summary>
public sealed class CardBehavior : ItemBehavior
{
	public const string BehaviorName = "Card";
	public const string ShowAction = "show";
	const float ShowRange = 140f;

	public override string Name => BehaviorName;

	public override IEnumerable<ItemActionInfo> GetActions( ItemInstance instance, ItemDefinition definition )
	{
		yield return new ItemActionInfo
		{
			Id = ShowAction,
			LabelKey = "ui.item.action.show",
			Order = 10
		};
	}

	public override IEnumerable<KeyValuePair<string, string>> GetTooltipLines( ItemInstance instance, ItemDefinition definition )
	{
		if ( instance.GetData( "number" ) is { Length: > 0 } number )
			yield return new( "ui.item.tip.card_number", $"#{number}" );

		if ( instance.GetData( "name" ) is { Length: > 0 } holder )
			yield return new( "ui.item.tip.card_holder", holder );
	}

	public override ItemActionResult Execute( ItemContext ctx, string actionId )
	{
		if ( !string.Equals( actionId, ShowAction, StringComparison.OrdinalIgnoreCase ) )
			return ItemActionResult.Fail( "err.item.unknown_action" );

		var pawns = ctx.Player.Server.Pawns;
		var mine = pawns?.Get( ctx.Player.Connection );
		if ( mine is null )
			return ItemActionResult.Fail( "err.command.no_pawn" );

		var details = FormatDetails( ctx.Instance );
		var targetPawn = PawnLook.Find( ctx.Player.Server.Scene, mine, ShowRange );
		var targetConnection = targetPawn?.GameObject.Network.Owner;

		if ( targetConnection is not null && targetConnection != ctx.Player.Connection && targetConnection.IsActive )
		{
			ctx.Player.Server.Notify( targetConnection, "ui.item.card_shown_to_you", new Dictionary<string, string>
			{
				["Item"] = ctx.Definition.DisplayName,
				["Details"] = details
			} );

			return ItemActionResult.Success(
				"ui.item.card_shown",
				new Dictionary<string, string>
				{
					["Item"] = ctx.Definition.DisplayName,
					["Details"] = details
				},
				modified: false );
		}

		return ItemActionResult.Success(
			"ui.item.card_inspect",
			new Dictionary<string, string>
			{
				["Item"] = ctx.Definition.DisplayName,
				["Details"] = details
			},
			modified: false );
	}

	static string FormatDetails( ItemInstance instance )
	{
		var parts = new List<string>();
		if ( instance.GetData( "number" ) is { Length: > 0 } number )
			parts.Add( $"#{number}" );
		if ( instance.GetData( "name" ) is { Length: > 0 } holder )
			parts.Add( holder );

		return parts.Count > 0 ? string.Join( " — ", parts ) : "—";
	}
}
