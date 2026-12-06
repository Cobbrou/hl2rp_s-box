namespace Nexus.Player;

/// <summary>
/// Operator-tunable death rules, the <c>death</c> section of <c>config.json</c> (docs/04-mecaniques.md §1.3).
/// A key missing from the file keeps the default below.
/// </summary>
public sealed class DeathSettings
{
	/// <summary>
	/// Seconds a dead player waits before they may respawn.
	/// </summary>
	public int RespawnSeconds { get; set; } = 30;

	/// <summary>
	/// Seconds after death when the host respawns the player on its own, so bodies don't linger. 0 = never.
	/// Never shorter than <see cref="RespawnSeconds"/>.
	/// </summary>
	public int AutoRespawnSeconds { get; set; } = 180;

	/// <summary>
	/// Health given back on respawn (1-100).
	/// </summary>
	public float RespawnHealth { get; set; } = 100f;

	/// <summary>
	/// Drop every weapon (items using the <c>Weapon</c> behavior) on the body (open question Q5).
	/// </summary>
	public bool DropWeapons { get; set; } = true;

	/// <summary>
	/// Drop items carrying any of these flags (Q5: contraband by default).
	/// </summary>
	public List<string> DropFlags { get; set; } = new() { "illegal" };

	/// <summary>
	/// Drop the whole inventory, except items flagged <see cref="KeepFlag"/>.
	/// </summary>
	public bool DropAll { get; set; }

	/// <summary>
	/// Items with this flag never drop on death, whatever the other rules say.
	/// </summary>
	public const string KeepFlag = "keep_on_death";

	/// <summary>
	/// Items with this flag always drop on death.
	/// </summary>
	public const string DropFlag = "drop_on_death";
}
