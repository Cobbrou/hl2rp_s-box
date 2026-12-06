#nullable enable

using System;
using Nexus.Doors;
using Nexus.Interaction;

namespace Nexus.Items.Behaviors;

/// <summary>
/// Physical door key bound to a <see cref="DoorComponent.DoorId"/> or a door <c>KeyGroup</c>
/// (docs/04-mecaniques.md §6). Can be used from inventory on the looked-at door, or simply carried to grant access.
/// </summary>
public sealed class KeyBehavior : ItemBehavior
{
	public const string BehaviorName = "Key";
	public const string UseKeyAction = "use_key";

	public const string DoorIdKey = "doorId";
	public const string KeyGroupKey = "keyGroup";
	public const string LabelKey = "label";

	const float KeyUseRange = 140f;

	public override string Name => BehaviorName;

	public override IEnumerable<ItemActionInfo> GetActions( ItemInstance instance, ItemDefinition definition )
	{
		yield return new ItemActionInfo
		{
			Id = UseKeyAction,
			LabelKey = "ui.item.action.use_key",
			Order = 10
		};
	}

	public override IEnumerable<KeyValuePair<string, string>> GetTooltipLines( ItemInstance instance, ItemDefinition definition )
	{
		var label = instance.GetData( LabelKey ) ?? instance.GetData( KeyGroupKey ) ?? instance.GetData( DoorIdKey );
		if ( !string.IsNullOrEmpty( label ) )
			yield return new( "ui.item.tip.key_door", label );
	}

	public override ItemActionResult Execute( ItemContext ctx, string actionId )
	{
		if ( !string.Equals( actionId, UseKeyAction, StringComparison.OrdinalIgnoreCase ) )
			return ItemActionResult.Fail( "err.item.unknown_action" );

		var server = ctx.Player.Server;
		var pawn = server.Pawns?.Get( ctx.Player.Connection );
		if ( pawn is null || !pawn.IsValid() )
			return ItemActionResult.Fail( "err.command.no_pawn" );

		var target = InteractionTargetFinder.Find( server.Scene, pawn, KeyUseRange );
		var door = target?.GetComponent<DoorComponent>();
		if ( door is null || server.Doors is null )
			return ItemActionResult.Fail( "err.door.none_looked_at" );

		var state = server.Doors.GetState( door.DoorId );
		if ( !DoorService.KeyMatchesDoor( ctx.Instance, door.DoorId, state?.KeyGroup ?? door.DefaultKeyGroup ) )
			return ItemActionResult.Fail( "err.door.wrong_key" );

		var message = server.Doors.TryToggleLock( ctx.Player, door );
		if ( message is not null && message.StartsWith( "err.", StringComparison.Ordinal ) )
			return ItemActionResult.Fail( message );

		return ItemActionResult.Success( message );
	}
}
