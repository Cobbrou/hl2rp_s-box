namespace Nexus.Commands;

/// <summary>
/// How a command argument is parsed and validated before the handler runs.
/// </summary>
public enum CommandArgumentType
{
	/// <summary>
	/// One token, as typed.
	/// </summary>
	Word,

	/// <summary>
	/// A whole number.
	/// </summary>
	Integer,

	/// <summary>
	/// An online player: SteamID, exact name or unique partial name.
	/// </summary>
	Player,

	/// <summary>
	/// A duration such as <c>30m</c>, <c>7d</c> or <c>0</c> (permanent). See <see cref="DurationParser"/>.
	/// </summary>
	Duration,

	/// <summary>
	/// Everything left on the line. Must be the last argument.
	/// </summary>
	Text
}
