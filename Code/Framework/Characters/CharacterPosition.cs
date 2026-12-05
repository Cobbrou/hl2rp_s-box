namespace Nexus.Characters;

/// <summary>
/// Where a character was when last saved. Only used if <see cref="Map"/> is the current map.
/// </summary>
public sealed class CharacterPosition
{
	/// <summary>
	/// Resource path of the scene, e.g. <c>scenes/dev.scene</c>.
	/// </summary>
	public string Map { get; set; } = "";
	public float X { get; set; }
	public float Y { get; set; }
	public float Z { get; set; }
	public float Yaw { get; set; }

	public Vector3 ToVector() => new( X, Y, Z );
}
