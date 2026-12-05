namespace Nexus.Characters;

/// <summary>
/// What a client sends to create a character. Untrusted: <see cref="CharacterValidator"/> checks every field.
/// </summary>
public sealed class CharacterCreateRequest
{
	public string Name { get; set; } = "";
	public string Description { get; set; } = "";
	public string Faction { get; set; } = "";
	public string Model { get; set; } = "";
	public int Age { get; set; }
	public int HeightCm { get; set; }
	public string Background { get; set; } = "";
}
