namespace Nexus.Player;

/// <summary>
/// Host-side movement consistency checks (ADR 0001 §4), the <c>movement</c> section of <c>config.json</c>.
/// Movement stays owned by the client; these checks only log and alert staff, they never block (MVP).
/// Distances in world units (about 40 per metre), speeds in units per second.
/// </summary>
public sealed class MovementSettings
{
	public bool Enabled { get; set; } = true;

	/// <summary>
	/// Seconds between two samples of each pawn's replicated position.
	/// </summary>
	public float SampleSeconds { get; set; } = 0.5f;

	/// <summary>
	/// Horizontal speed above which a sample is suspicious. Sprinting is 210 (PawnMovement); the margin absorbs network jitter and shoves.
	/// </summary>
	public float MaxHorizontalSpeed { get; set; } = 640f;

	/// <summary>
	/// Upward speed above which a sample is suspicious (jumping peaks near 270, ladders are slower). Falling is never checked.
	/// </summary>
	public float MaxRiseSpeed { get; set; } = 520f;

	/// <summary>
	/// A horizontal jump longer than this between two samples is reported as a teleport.
	/// </summary>
	public float TeleportDistance { get; set; } = 1000f;

	/// <summary>
	/// Seconds of immunity after a teleport or spawn requested by the host (respawn, /goto, /bring, forcefield push).
	/// </summary>
	public float GraceSeconds { get; set; } = 3f;

	/// <summary>
	/// Minimum seconds between two alerts about the same player, so a cheater doesn't flood the logs.
	/// </summary>
	public float AlertCooldownSeconds { get; set; } = 30f;
}
