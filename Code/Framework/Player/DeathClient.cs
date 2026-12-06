#nullable enable

namespace Nexus.Player;

/// <summary>
/// Client-side copy of this player's death timers, as last sent by the host (<see cref="DeathNet"/>).
/// Read by the death screen; whether the body is dead is <see cref="NexusPawn.IsDead"/>.
/// Added to the NexusServer object on every machine.
/// </summary>
[Title( "Death Client" ), Category( "Nexus" ), Icon( "skull" )]
public sealed class DeathClient : Component
{
	public static DeathClient? Current => Game.ActiveScene?.Get<DeathClient>();

	/// <summary>
	/// True between a death notice and the next respawn notice.
	/// </summary>
	public bool IsDead { get; private set; }

	/// <summary>
	/// Counts down to the moment a respawn may be requested.
	/// </summary>
	public TimeUntil UntilRespawnAllowed { get; private set; }

	/// <summary>
	/// Counts down to the automatic respawn. Meaningless when <see cref="HasAutoRespawn"/> is false.
	/// </summary>
	public TimeUntil UntilAutoRespawn { get; private set; }

	public bool HasAutoRespawn { get; private set; }

	/// <summary>
	/// Bumped on every update, for UI build hashes.
	/// </summary>
	public int Version { get; private set; }

	internal void ApplyDeath( float respawnInSeconds, float autoRespawnInSeconds )
	{
		IsDead = true;
		UntilRespawnAllowed = respawnInSeconds;
		HasAutoRespawn = autoRespawnInSeconds > 0f;
		UntilAutoRespawn = autoRespawnInSeconds;
		Version++;
	}

	internal void ApplyAlive()
	{
		IsDead = false;
		Version++;
	}
}
