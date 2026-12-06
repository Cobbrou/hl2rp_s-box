#nullable enable

using System;
using System.Threading.Tasks;

namespace Nexus.Persistence;

/// <summary>
/// Host-only owner of the active map's single <see cref="WorldStateRecord"/> so containers,
/// vendors and doors share one persisted document without overwriting each other.
/// </summary>
public sealed class WorldStateService
{
	readonly IPersistenceProvider persistence;
	readonly NexusLogger logger;
	readonly string mapId;

	public WorldStateRecord State { get; private set; }
	public bool IsDirty { get; private set; }

	public WorldStateService( IPersistenceProvider persistence, NexusLogger logger, string mapId )
	{
		this.persistence = persistence;
		this.logger = logger;
		this.mapId = mapId;
		State = new WorldStateRecord { Map = mapId };
	}

	public async Task Load()
	{
		try
		{
			State = await persistence.LoadWorldState( mapId ) ?? new WorldStateRecord { Map = mapId };
			if ( string.IsNullOrEmpty( State.Map ) )
				State.Map = mapId;
		}
		catch ( Exception e )
		{
			logger.Write( "world.load_failed", $"Could not load world state for '{mapId}': {e.Message}" );
			State = new WorldStateRecord { Map = mapId };
		}
	}

	public void MarkDirty()
	{
		IsDirty = true;
	}

	public async Task SaveIfDirty()
	{
		if ( !IsDirty )
			return;

		await SaveNow();
	}

	public async Task SaveNow()
	{
		try
		{
			IsDirty = false;
			await persistence.SaveWorldState( State );
		}
		catch ( Exception e )
		{
			IsDirty = true;
			logger.Write( "world.save_failed", $"Could not save world state for '{mapId}': {e.Message}" );
		}
	}
}
