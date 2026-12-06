#nullable enable

using System;
using Nexus.Factions;

namespace Nexus.Characters;

/// <summary>
/// Who knows whom (docs/04-mecaniques.md §1.4). Names are private: each player only ever receives the
/// names their character knows, keyed by the connection of the player who plays that character.
/// Host only; delivery is done by <see cref="RecognitionNet"/> from <see cref="NexusServer"/>.
/// </summary>
public sealed class RecognitionService
{
	readonly CharacterService characters;
	readonly FactionRegistry factions;
	readonly NexusLogger logger;
	readonly HashSet<Guid> dirty = new();
	bool allDirty;
	int lastRosterVersion = -1;

	public RecognitionService( CharacterService characters, FactionRegistry factions, NexusLogger logger )
	{
		this.characters = characters;
		this.factions = factions;
		this.logger = logger;
	}

	/// <summary>
	/// The name under which <paramref name="viewer"/> knows <paramref name="other"/>, or null if they are strangers.
	/// </summary>
	public string? KnownName( CharacterRecord viewer, CharacterRecord other )
	{
		if ( viewer.Id == other.Id )
			return characters.DisplayName( other );

		if ( viewer.Recognized.TryGetValue( other.Id, out var known ) )
			return known;

		if ( string.Equals( viewer.Faction, other.Faction, StringComparison.OrdinalIgnoreCase )
			&& factions.Get( viewer.Faction ) is { MembersRecognizeEachOther: true } )
			return characters.DisplayName( other );

		return null;
	}

	/// <summary>
	/// Every name the character played on <paramref name="viewerConnection"/> knows among the characters in play,
	/// keyed by the connection playing them. Empty if that connection plays no character.
	/// </summary>
	public Dictionary<Guid, string> KnownNames( Guid viewerConnection )
	{
		var names = new Dictionary<Guid, string>();
		var playing = characters.Active.ToList();
		var viewer = playing.FirstOrDefault( p => p.ConnectionId == viewerConnection ).Character;
		if ( viewer is null )
			return names;

		foreach ( var (connectionId, other) in playing )
		{
			if ( connectionId == viewerConnection )
				continue;

			if ( KnownName( viewer, other ) is { } name )
				names[connectionId] = name;
		}

		return names;
	}

	/// <summary>
	/// <paramref name="introducer"/> introduces themselves to <paramref name="target"/> as <paramref name="name"/>,
	/// which may be false. The target remembers it (saved with the target's next save).
	/// </summary>
	public void Introduce( CharacterRecord introducer, CharacterRecord target, Guid targetConnection, string name )
	{
		target.Recognized[introducer.Id] = name;
		dirty.Add( targetConnection );

		logger.Write( "character.introduced", $"{introducer.Name} introduced themselves to {target.Name} as {name}",
			new LogActor { SteamId = introducer.OwnerSteamId, CharacterId = introducer.Id, Name = introducer.Name },
			new LogActor { SteamId = target.OwnerSteamId, CharacterId = target.Id, Name = target.Name },
			new Dictionary<string, object?> { ["name"] = name, ["real"] = name == introducer.Name } );
	}

	/// <summary>
	/// Connections whose known names must be sent again, with those names. A change in who plays what
	/// (load, unload, faction change) resends to everyone. Clears the pending list.
	/// </summary>
	public List<(Guid ConnectionId, Dictionary<Guid, string> Names)> TakePending( IEnumerable<Guid> online )
	{
		if ( characters.RosterVersion != lastRosterVersion )
		{
			lastRosterVersion = characters.RosterVersion;
			allDirty = true;
		}

		var pending = new List<(Guid, Dictionary<Guid, string>)>();
		if ( !allDirty && dirty.Count == 0 )
			return pending;

		foreach ( var connectionId in online )
		{
			if ( allDirty || dirty.Contains( connectionId ) )
				pending.Add( (connectionId, KnownNames( connectionId )) );
		}

		allDirty = false;
		dirty.Clear();
		return pending;
	}
}
