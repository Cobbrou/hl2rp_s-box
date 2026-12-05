#nullable enable

using Nexus.Accounts;

namespace Nexus.Characters;

/// <summary>
/// Extension points of the character lifecycle (docs/05-architecture.md §6). Implement it on a component
/// placed in the scene (normally on the NexusServer object); every implementation is called, on the host only.
/// Every method has a default, so implement only what you need.
/// </summary>
public interface ICharacterHooks
{
	/// <summary>
	/// Veto a creation after the framework's own checks passed. Return an error localization key to refuse,
	/// or null to allow. The first refusal wins.
	/// </summary>
	string? CanCreateCharacter( AccountSession account, CharacterCreateRequest request ) => null;

	/// <summary>
	/// A character was just created, before its first save: changes made here (e.g. to
	/// <see cref="CharacterRecord.Data"/>) are persisted.
	/// </summary>
	void OnCharacterCreated( AccountSession account, CharacterRecord character ) { }

	/// <summary>
	/// A player started playing a character; the pawn is spawned.
	/// </summary>
	void OnCharacterLoaded( AccountSession account, CharacterRecord character ) { }

	/// <summary>
	/// A player stopped playing a character (back to the menu or disconnected), just before it is saved.
	/// </summary>
	void OnCharacterUnloaded( AccountSession account, CharacterRecord character ) { }

	/// <summary>
	/// Staff moved a played character to another faction (<c>/setfaction</c>). Rank, class and model are already
	/// updated; changes made here are saved. Use it for faction-specific data (unit name, CID, faction items).
	/// </summary>
	void OnCharacterFactionChanged( AccountSession account, CharacterRecord character, string previousFaction ) { }
}
