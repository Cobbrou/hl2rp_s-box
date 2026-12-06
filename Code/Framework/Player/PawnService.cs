#nullable enable

using System;

namespace Nexus.Player;

/// <summary>
/// Spawns, finds, moves and removes player pawns. Host only.
/// </summary>
public sealed class PawnService
{
	readonly Scene scene;
	readonly NexusLogger logger;
	readonly Dictionary<Guid, NexusPawn> pawns = new();

	public PawnService( Scene scene, NexusLogger logger )
	{
		this.scene = scene;
		this.logger = logger;
	}

	public NexusPawn? Get( Connection connection ) => Get( connection.Id );

	/// <summary>
	/// Every live player pawn.
	/// </summary>
	public IEnumerable<NexusPawn> All => pawns.Values.Where( p => p.IsValid() );

	public NexusPawn? Get( Guid connectionId )
	{
		return pawns.TryGetValue( connectionId, out var pawn ) && pawn.IsValid() ? pawn : null;
	}

	/// <summary>
	/// Spawn <paramref name="prefab"/> for <paramref name="owner"/>, replacing any pawn they already have.
	/// The prefab must have a <see cref="NexusPawn"/> on its root. <paramref name="configure"/> runs before the
	/// pawn is networked, so what it sets is part of the initial state every client receives.
	/// </summary>
	public NexusPawn? Spawn( Connection owner, GameObject prefab, Transform at, Action<NexusPawn>? configure = null )
	{
		Despawn( owner );

		var go = prefab.Clone( new CloneConfig { Name = $"Pawn - {owner.DisplayName}", StartEnabled = false, Transform = at.WithScale( 1 ) } );
		var pawn = go.Components.Get<NexusPawn>( true );
		if ( pawn is null )
		{
			go.Destroy();
			logger.Write( "pawn.spawn_failed", $"Player prefab {prefab.Name} has no NexusPawn component" );
			return null;
		}

		configure?.Invoke( pawn );
		go.NetworkSpawn( true, owner );
		pawns[owner.Id] = pawn;
		return pawn;
	}

	public void Despawn( Connection owner )
	{
		if ( pawns.Remove( owner.Id, out var pawn ) && pawn.IsValid() )
			pawn.GameObject.Destroy();
	}

	/// <summary>
	/// A spawn point of the scene, chosen at random, or <paramref name="fallback"/> if the map has none.
	/// </summary>
	public Transform FindSpawn( Transform fallback )
	{
		var points = scene.GetAll<SpawnPoint>().ToList();
		if ( points.Count == 0 )
			return fallback;

		return points[Random.Shared.Next( points.Count )].WorldTransform;
	}

	public void Teleport( NexusPawn pawn, Vector3 position, Angles facing ) => pawn.TeleportTo( position, facing );

	public void SetObserver( NexusPawn pawn, bool observer ) => pawn.IsObserver = observer;
}
