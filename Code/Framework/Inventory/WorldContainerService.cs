#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Persistence;
using Nexus.Player;

namespace Nexus.Inventory;

/// <summary>
/// Host-only service binding scene <see cref="WorldContainer"/> components to persisted inventories
/// stored in <see cref="WorldStateRecord"/> and validating distance/lock access.
/// </summary>
public sealed class WorldContainerService
{
	readonly Scene scene;
	readonly IPersistenceProvider persistence;
	readonly NexusLogger logger;
	readonly InventoryService inventory;
	readonly PawnService pawns;
	readonly string mapId;

	readonly Dictionary<Guid, WorldContainer> byInventoryId = new();
	readonly Dictionary<string, WorldContainer> byContainerId = new( StringComparer.OrdinalIgnoreCase );
	WorldStateRecord state = new();

	public WorldContainerService(
		Scene scene,
		IPersistenceProvider persistence,
		NexusLogger logger,
		InventoryService inventory,
		PawnService pawns,
		string mapId )
	{
		this.scene = scene;
		this.persistence = persistence;
		this.logger = logger;
		this.inventory = inventory;
		this.pawns = pawns;
		this.mapId = mapId;
	}

	/// <summary>
	/// Load the map's <see cref="WorldStateRecord"/> and attach every <see cref="WorldContainer"/> in the scene.
	/// </summary>
	public async Task Load()
	{
		state = await persistence.LoadWorldState( mapId ) ?? new WorldStateRecord { Map = mapId };
		var stateDirty = false;

		foreach ( var container in scene.GetAll<WorldContainer>() )
		{
			if ( string.IsNullOrWhiteSpace( container.ContainerId ) )
			{
				logger.Write( "content.invalid", $"WorldContainer on '{container.GameObject.Name}' has no ContainerId, skipped" );
				continue;
			}

			if ( !byContainerId.TryAdd( container.ContainerId, container ) )
			{
				logger.Write( "content.invalid", $"Duplicate WorldContainer ID '{container.ContainerId}' on '{container.GameObject.Name}', skipped" );
				continue;
			}

			var entry = state.Containers.FirstOrDefault( c => string.Equals( c.Id, container.ContainerId, StringComparison.OrdinalIgnoreCase ) );
			InventoryRecord? inv = null;

			if ( entry is not null )
				inv = await inventory.GetOrLoad( entry.InventoryId );

			if ( inv is null )
			{
				inv = inventory.CreateInventory(
					new InventoryOwner { Type = InventoryOwnerType.Container, Id = container.ContainerId },
					Math.Max( 1, container.Width ),
					Math.Max( 1, container.Height ),
					container.DisplayName );

				if ( entry is null )
				{
					state.Containers.Add( new WorldContainerState { Id = container.ContainerId, InventoryId = inv.Id } );
				}
				else
				{
					entry.InventoryId = inv.Id;
				}

				stateDirty = true;
			}

			container.HostInventoryId = inv.Id;
			byInventoryId[inv.Id] = container;
		}

		if ( stateDirty )
		{
			await persistence.SaveWorldState( state );
			await inventory.SaveDirty();
		}
	}

	/// <summary>
	/// Open <paramref name="container"/> as the caller's secondary inventory if in range and unlocked.
	/// </summary>
	public InventoryResult TryOpen( PlayerContext ctx, WorldContainer container )
	{
		if ( !ctx.HasCharacter )
			return InventoryResult.Fail( "err.command.no_character" );

		if ( !container.IsValid() || container.HostInventoryId == Guid.Empty )
			return InventoryResult.Fail( "err.inventory.not_found" );

		var error = ValidateAccess( ctx, container.HostInventoryId );
		if ( error is not null )
			return InventoryResult.Fail( error );

		if ( !inventory.OpenSecondary( ctx, container.HostInventoryId, container.DisplayName ) )
			return InventoryResult.Fail( "err.inventory.not_found" );

		logger.Write( "container.open", $"{ctx.Character!.Name} opened container {container.ContainerId}", ctx.Actor,
			payload: new Dictionary<string, object?>
			{
				["containerId"] = container.ContainerId,
				["inventoryId"] = container.HostInventoryId
			} );

		return InventoryResult.Success( openInventoryId: container.HostInventoryId );
	}

	/// <summary>
	/// Access validator plugged into <see cref="InventoryService.ValidateExternalAccess"/>.
	/// </summary>
	public string? ValidateAccess( PlayerContext ctx, Guid inventoryId )
	{
		if ( !byInventoryId.TryGetValue( inventoryId, out var container ) )
			return null;

		if ( !container.IsValid() )
			return "err.inventory.not_found";

		if ( container.IsLocked )
			return "err.container.locked";

		var pawn = pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() )
			return "err.command.no_pawn";

		var maxRange = container.InteractRange > 0f ? container.InteractRange : inventory.Settings.InteractRange;
		var distance = Vector3.DistanceBetween( pawn.EyePosition, container.WorldPosition );
		if ( distance > maxRange )
			return "err.container.too_far";

		return null;
	}
}
