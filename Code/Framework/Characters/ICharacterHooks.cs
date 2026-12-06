#nullable enable

using Nexus.Accounts;

namespace Nexus.Characters;

/// <summary>
/// Extension points of the character lifecycle (docs/05-architecture.md §6). Implement it on a
/// <see cref="GameObjectSystem"/> (created by the engine in every scene, nothing to place: the schema's way in)
/// or on a component in the scene. Every implementation is called, on the host only.
/// Every method has a default, so implement only what you need.
/// </summary>
public interface ICharacterHooks
{
	/// <summary>
	/// At startup the host reads every stored character once (deleted ones included); called for each.
	/// Use it to build your own index (e.g. numbers that must stay unique). Changes to the record are not saved.
	/// </summary>
	void OnCharacterIndexed( CharacterRecord character ) { }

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

	/// <summary>
	/// A character's rank changed (<c>/setrank</c>). Changes made to <see cref="CharacterRecord.Data"/> are saved.
	/// </summary>
	void OnCharacterRankChanged( CharacterRecord character, string? previousRank ) { }

	/// <summary>
	/// A character's class/division changed (<c>/setclass</c>). Changes made to <see cref="CharacterRecord.Data"/> are saved.
	/// </summary>
	void OnCharacterClassChanged( CharacterRecord character, string? previousClass ) { }

	/// <summary>
	/// Optional schema display name override (e.g. Combine unit designation <c>C45.i4.UNION-312</c>).
	/// Return null to use <see cref="CharacterRecord.Name"/>.
	/// </summary>
	string? GetDisplayName( CharacterRecord character ) => null;
}
