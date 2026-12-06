namespace Nexus.Characters;

/// <summary>
/// Operator-tunable character rules, the <c>characters</c> section of <c>config.json</c>.
/// A key missing from the file keeps the default below.
/// </summary>
public sealed class CharacterSettings
{
	public int NameMinLength { get; set; } = 3;
	public int NameMaxLength { get; set; } = 32;
	public int DescriptionMinLength { get; set; } = 20;
	public int DescriptionMaxLength { get; set; } = 512;
	public int BackgroundMaxLength { get; set; } = 2000;
	public int AgeMin { get; set; } = 18;
	public int AgeMax { get; set; } = 90;
	public int HeightMinCm { get; set; } = 140;
	public int HeightMaxCm { get; set; } = 215;

	/// <summary>
	/// Days during which a deleted character can be restored.
	/// </summary>
	public int DeleteGraceDays { get; set; } = 7;

	/// <summary>
	/// Seconds between automatic saves of the characters being played.
	/// </summary>
	public int AutosaveSeconds { get; set; } = 60;

	/// <summary>
	/// How close (in world units, about 40 per metre) a player must be to introduce themselves to someone.
	/// </summary>
	public float IntroduceRange { get; set; } = 120f;

	/// <summary>
	/// Range of <c>/introduceall</c>: everyone within normal speaking distance (the IC chat range by default).
	/// </summary>
	public float IntroduceAllRange { get; set; } = 400f;
}
