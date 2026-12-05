namespace Nexus.Chat;

/// <summary>
/// Operator-tunable chat rules, the <c>chat</c> section of <c>config.json</c>. Per-class values are keyed by
/// <see cref="ChatClass.Id"/>; a class missing from a dictionary keeps its own default.
/// </summary>
public sealed class ChatSettings
{
	/// <summary>
	/// Longest message accepted, in characters.
	/// </summary>
	public int MaxLength { get; set; } = 256;

	/// <summary>
	/// Hearing distance overrides, in world units (about 40 per metre): <c>{ "ic": 400, "whisper": 120 }</c>.
	/// </summary>
	public Dictionary<string, float> Ranges { get; set; } = new();

	/// <summary>
	/// Cooldown overrides, in seconds: <c>{ "ooc": 10 }</c>.
	/// </summary>
	public Dictionary<string, float> Cooldowns { get; set; } = new();

	/// <summary>
	/// Classes switched off, e.g. <c>["ooc"]</c> to close global OOC.
	/// </summary>
	public List<string> Disabled { get; set; } = new();

	/// <summary>
	/// How far proximity voice carries, in world units (about 15 m by default).
	/// </summary>
	public float VoiceRange { get; set; } = 600f;
}
