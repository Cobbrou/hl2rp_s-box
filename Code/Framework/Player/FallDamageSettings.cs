namespace Nexus.Player;

/// <summary>
/// Fall damage, computed on the host from replicated positions (<c>fallDamage</c> section of the server config).
/// </summary>
public sealed class FallDamageSettings
{
	public bool Enabled { get; set; } = true;

	/// <summary>
	/// Downward speed at impact (u/s) below which a landing never hurts (about a 5 m drop).
	/// </summary>
	public float SafeSpeed { get; set; } = 580f;

	/// <summary>
	/// Downward speed at impact (u/s) that deals <see cref="FatalDamage"/> (about an 18 m drop). Damage scales linearly in between.
	/// </summary>
	public float FatalSpeed { get; set; } = 1050f;

	/// <summary>
	/// Damage dealt at <see cref="FatalSpeed"/> and above.
	/// </summary>
	public float FatalDamage { get; set; } = 100f;

	/// <summary>
	/// Any replicated movement faster than this (u/s) is a teleport, never a fall.
	/// </summary>
	public float TeleportSpeed { get; set; } = 3000f;

	/// <summary>
	/// Seconds without fall damage after a teleport or spawn requested by the host.
	/// </summary>
	public float GraceSeconds { get; set; } = 2f;
}
