namespace Nexus.Characters;

/// <summary>
/// Characters read from storage, plus the documents that could not be read. Unreadable documents are
/// reported, never replaced: the caller logs them and carries on without them.
/// </summary>
public sealed class CharacterLoadResult
{
	public List<CharacterRecord> Characters { get; } = new();

	/// <summary>
	/// One human-readable line per unreadable document.
	/// </summary>
	public List<string> Errors { get; } = new();
}
