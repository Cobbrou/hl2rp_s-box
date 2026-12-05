#nullable enable

namespace Nexus.Characters;

/// <summary>
/// Outcome of a <see cref="CharacterService"/> operation. <see cref="MessageKey"/> is a localization token.
/// </summary>
public sealed class CharacterResult
{
	public bool Ok { get; private init; }
	public string? MessageKey { get; private init; }
	public Dictionary<string, string>? Args { get; private init; }
	public CharacterRecord? Character { get; private init; }

	public static CharacterResult Success( CharacterRecord character, string? messageKey = null, Dictionary<string, string>? args = null ) => new()
	{
		Ok = true,
		Character = character,
		MessageKey = messageKey,
		Args = args
	};

	public static CharacterResult Fail( string errorKey, Dictionary<string, string>? args = null ) => new()
	{
		Ok = false,
		MessageKey = errorKey,
		Args = args
	};
}
