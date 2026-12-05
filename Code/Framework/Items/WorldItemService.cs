#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Inventory;
using Nexus.Player;

namespace Nexus.Items;

/// <summary>
/// Host-only service managing physical <see cref="WorldItem"/> props: dropping from inventory, picking up
/// with distance/LOS validation, and automatic cleanup of expired ground items (docs/04-mecaniques.md §3.4).
/// </summary>
public sealed class WorldItemService
{
	const float DropForwardDistance = 48f;
	const float DropWallPadding = 10f;

	readonly Scene scene;
	readonly NexusLogger logger;
	readonly ItemRegistry items;
	readonly InventoryService inventory;
	readonly PawnService pawns;

	readonly List<WorldItem> active = new();
	readonly HashSet<Guid> pickupInFlight = new();

	public WorldItemService(
		Scene scene,
		NexusLogger logger,
		ItemRegistry items,
		InventoryService inventory,
		PawnService pawns )
	{
		this.scene = scene;
		this.logger = logger;
		this.items = items;
		this.inventory = inventory;
		this.pawns = pawns;
	}

	public IReadOnlyList<WorldItem> Active => active;

	/// <summary>
	/// Drop an item from an accessible inventory onto the ground in front of the player.
	/// </summary>
	public InventoryResult Drop( PlayerContext ctx, Guid inventoryId, Guid itemId )
	{
		var pawn = pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() )
			return InventoryResult.Fail( "err.command.no_pawn" );

		if ( pawn.IsObserver )
			return InventoryResult.Fail( "err.world_item.observer_drop" );

		var take = inventory.TryTakeForWorldDrop( ctx, inventoryId, itemId, out var instance );
		if ( !take.Ok || instance is null )
			return take;

		var (pos, rot) = ComputeDropTransform( pawn );
		var worldItem = Spawn( instance, pos, rot, persistent: false );

		logger.Write( "item.drop",
			$"{ctx.Character!.Name} dropped {instance.Quantity}x {instance.Definition}",
			ctx.Actor,
			payload: new Dictionary<string, object?>
			{
				["item"] = instance.Definition,
				["instance"] = instance.Id,
				["quantity"] = instance.Quantity,
				["from"] = inventoryId,
				["x"] = pos.x,
				["y"] = pos.y,
				["z"] = pos.z
			} );

		var def = items.Get( instance.Definition );
		return InventoryResult.Success( "ui.item.dropped", new() { ["Item"] = def?.DisplayName ?? instance.Definition }, instance );
	}

	/// <summary>
	/// Spawn a physical <see cref="WorldItem"/> in the scene for an existing <see cref="ItemInstance"/>.
	/// </summary>
	public WorldItem Spawn( ItemInstance instance, Vector3 position, Rotation rotation, bool persistent )
	{
		var def = items.Get( instance.Definition );
		var go = scene.CreateObject();
		go.Name = $"WorldItem ({instance.Definition})";
		go.WorldPosition = position;
		go.WorldRotation = rotation;

		var worldItem = go.AddComponent<WorldItem>();
		worldItem.DefinitionId = instance.Definition;
		worldItem.Quantity = instance.Quantity;
		worldItem.ModelPath = def?.Model?.ResourcePath ?? WorldItem.DefaultModelPath;
		worldItem.ModelScale = def?.WorldScale ?? 0.25f;
		worldItem.Tint = def?.Tint ?? Color.White;
		worldItem.IsPersistent = persistent;
		worldItem.HostInstance = instance;
		worldItem.SpawnedAtUtc = DateTime.UtcNow;
		worldItem.ApplyVisuals();

		go.NetworkSpawn( true, null );
		active.Add( worldItem );
		inventory.TrackWorldInstance( instance.Id );
		return worldItem;
	}

	/// <summary>
	/// Pick up a <see cref="WorldItem"/> into the caller's primary inventory, preserving its GUID and Data.
	/// </summary>
	public async Task<InventoryResult> TryPickup( PlayerContext ctx, WorldItem worldItem )
	{
		if ( !ctx.HasCharacter )
			return InventoryResult.Fail( "err.command.no_character" );

		if ( !worldItem.IsValid() || worldItem.HostInstance is null )
			return InventoryResult.Fail( "err.world_item.gone" );

		var pawn = pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() )
			return InventoryResult.Fail( "err.command.no_pawn" );

		var distance = Vector3.DistanceBetween( pawn.EyePosition, worldItem.WorldPosition );
		if ( distance > inventory.Settings.InteractRange )
			return InventoryResult.Fail( "err.world_item.too_far" );

		var trace = scene.Trace.Ray( pawn.EyePosition, worldItem.WorldPosition )
			.IgnoreGameObjectHierarchy( pawn.GameObject )
			.IgnoreGameObjectHierarchy( worldItem.GameObject )
			.Run();
		if ( trace.Hit )
			return InventoryResult.Fail( "err.world_item.blocked" );

		var instance = worldItem.HostInstance;
		if ( !pickupInFlight.Add( instance.Id ) )
			return InventoryResult.Fail( "err.world_item.gone" );

		try
		{
			var insert = await inventory.TryInsertFromWorld( ctx, instance );
			if ( !insert.Ok )
				return insert;

			worldItem.HostInstance = null;
			active.Remove( worldItem );
			if ( worldItem.IsValid() )
				worldItem.GameObject.Destroy();

			logger.Write( "item.pickup",
				$"{ctx.Character!.Name} picked up {instance.Quantity}x {instance.Definition}",
				ctx.Actor,
				payload: new Dictionary<string, object?>
				{
					["item"] = instance.Definition,
					["instance"] = instance.Id,
					["quantity"] = instance.Quantity
				} );

			var def = items.Get( instance.Definition );
			return InventoryResult.Success( "ui.item.picked_up", new() { ["Item"] = def?.DisplayName ?? instance.Definition }, instance );
		}
		finally
		{
			pickupInFlight.Remove( instance.Id );
		}
	}

	/// <summary>
	/// Remove non-persistent ground items older than <see cref="InventorySettings.WorldItemLifetimeSeconds"/>.
	/// </summary>
	public void CleanupExpired()
	{
		var lifetime = inventory.Settings.WorldItemLifetimeSeconds;
		if ( lifetime <= 0 || active.Count == 0 )
			return;

		var cutoff = DateTime.UtcNow.AddSeconds( -lifetime );
		for ( var i = active.Count - 1; i >= 0; i-- )
		{
			var item = active[i];
			if ( !item.IsValid() )
			{
				active.RemoveAt( i );
				continue;
			}

			if ( item.IsPersistent || item.SpawnedAtUtc > cutoff )
				continue;

			var instance = item.HostInstance;
			item.HostInstance = null;
			active.RemoveAt( i );
			item.GameObject.Destroy();

			if ( instance is not null )
			{
				inventory.UntrackWorldInstance( instance.Id );
				logger.Write( "item.cleanup", $"Cleaned up expired world item {instance.Quantity}x {instance.Definition}",
					payload: new Dictionary<string, object?>
					{
						["item"] = instance.Definition,
						["instance"] = instance.Id,
						["quantity"] = instance.Quantity
					} );
			}
		}
	}

	(Vector3 Position, Rotation Rotation) ComputeDropTransform( NexusPawn pawn )
	{
		var eye = pawn.EyePosition;
		var forward = pawn.EyeRotation.Forward;
		var target = eye + forward * DropForwardDistance;

		var trace = scene.Trace.Ray( eye, target )
			.IgnoreGameObjectHierarchy( pawn.GameObject )
			.Run();

		var pos = trace.Hit ? trace.HitPosition - forward * DropWallPadding : target;
		var rot = Rotation.FromYaw( pawn.FacingYaw );
		return (pos, rot);
	}
}
