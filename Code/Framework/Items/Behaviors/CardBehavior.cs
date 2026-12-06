#nullable enable

using System;
using Nexus.Player;

namespace Nexus.Items.Behaviors;

/// <summary>
/// Identification cards, badges and licences (docs/04-mecaniques.md §3.3, §4.1).
/// Reads optional instance data keys (<c>number</c>, <c>name</c>, <c>issuedAt</c>) for tooltips and
/// opens a full inspection card on the target player when shown.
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

		if ( instance.GetData( "issuedAt" ) is { Length: > 0 } issuedAt )
			yield return new( "ui.item.tip.card_issued", issuedAt );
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
			ShowCardWindow( ctx.Player.Server, targetConnection, ctx.Definition, ctx.Instance );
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

		ShowCardWindow( ctx.Player.Server, ctx.Player.Connection, ctx.Definition, ctx.Instance );
		return ItemActionResult.Success(
			"ui.item.card_inspect",
			new Dictionary<string, string>
			{
				["Item"] = ctx.Definition.DisplayName,
				["Details"] = details
			},
			modified: false );
	}

	/// <summary>
	/// Open the inspection overlay on <paramref name="recipient"/> displaying the card's printed fields.
	/// </summary>
	public static void ShowCardWindow( NexusServer server, Connection recipient, ItemDefinition definition, ItemInstance instance )
	{
		var title = Translate( definition.DisplayName );
		var lines = new List<string>();

		if ( instance.GetData( "number" ) is { Length: > 0 } number )
			lines.Add( $"{Translate( "ui.item.tip.card_number" )} : #{number}" );

		if ( instance.GetData( "name" ) is { Length: > 0 } holder )
			lines.Add( $"{Translate( "ui.item.tip.card_holder" )} : {holder}" );

		if ( instance.GetData( "issuedAt" ) is { Length: > 0 } issuedAt )
			lines.Add( $"{Translate( "ui.item.tip.card_issued" )} : {issuedAt}" );

		var body = lines.Count > 0 ? string.Join( "\n", lines ) : "—";
		server.Interaction?.ShowInspect( recipient, title, body );
	}

	public static string FormatDetails( ItemInstance instance )
	{
		var parts = new List<string>();
		if ( instance.GetData( "number" ) is { Length: > 0 } number )
			parts.Add( $"#{number}" );
		if ( instance.GetData( "name" ) is { Length: > 0 } holder )
			parts.Add( holder );

		return parts.Count > 0 ? string.Join( " — ", parts ) : "—";
	}

	static string Translate( string token )
	{
		var clean = token.StartsWith( '#' ) ? token[1..] : token;
		var translated = Language.GetPhrase( clean );
		return string.IsNullOrEmpty( translated ) ? token : translated;
	}
}
