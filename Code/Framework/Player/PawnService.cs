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

	/// <summary>
	/// Raised with the connection ID whenever the host places a pawn itself (spawn or teleport), so movement
	/// checks don't mistake it for a cheat.
	/// </summary>
	public event Action<Guid>? HostMoved;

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
		HostMoved?.Invoke( owner.Id );
		return pawn;
	}

	public void Despawn( Connection owner )
	{
		if ( pawns.Remove( owner.Id, out var pawn ) && pawn.IsValid() )
			pawn.GameObject.Destroy();
	}

	/// <summary>
	/// A spawn point of the scene, chosen at random among those whose GameObject has one of <paramref name="tags"/>
	/// (a faction's spawn tags). No tag given, or no point carries one: any spawn point. None in the map:
	/// <paramref name="fallback"/>.
	/// </summary>
	public Transform FindSpawn( Transform fallback, IReadOnlyCollection<string>? tags = null )
	{
		var points = scene.GetAll<SpawnPoint>().Where( p => p.IsValid() && p.Active ).ToList();
		if ( points.Count == 0 )
			return fallback;

		if ( tags is { Count: > 0 } )
		{
			// GameObject tags are lower-cased on add and compared case-insensitively.
			var tagged = points.Where( p => tags.Any( t => !string.IsNullOrWhiteSpace( t ) && p.GameObject.Tags.Has( t ) ) ).ToList();
			if ( tagged.Count > 0 )
				points = tagged;
		}

		return points[Random.Shared.Next( points.Count )].WorldTransform;
	}

	public void Teleport( NexusPawn pawn, Vector3 position, Angles facing )
	{
		if ( pawn.Network.OwnerId != Guid.Empty )
			HostMoved?.Invoke( pawn.Network.OwnerId );

		pawn.TeleportTo( position, facing );
	}

	public void SetObserver( NexusPawn pawn, bool observer ) => pawn.IsObserver = observer;
}
