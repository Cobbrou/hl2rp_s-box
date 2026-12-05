#nullable enable

using System;
using Nexus.Accounts;
using Nexus.Characters;

namespace Nexus.HL2.Identity;

/// <summary>
/// Issues the citizen ID (CID, docs/03-factions-classes.md §2.1): a unique 5-digit number stored in
/// <c>Character.Data["hl2.cid"]</c>, given to members of factions tagged <see cref="FactionTag"/> at creation,
/// when staff moves a character into such a faction, or on first play if the character predates it. A CID is never reused, even after deletion
/// (datafiles will refer to it). Hooked into the framework as a scene system: nothing to place in maps.
/// </summary>
public sealed class CidSystem : GameObjectSystem<CidSystem>, ICharacterHooks
{
	public const string DataKey = "hl2.cid";

	/// <summary>
	/// Faction tag (<see cref="Factions.FactionDefinition.Tags"/>) whose members get a CID.
	/// </summary>
	public const string FactionTag = "hl2.cid";

	public const int Min = 10000;
	public const int MaxExclusive = 100000;

	const int RandomAttempts = 64;

	/// <summary>
	/// Every CID ever issued, filled at startup from the stored characters. Host only.
	/// 🔍 Rebuilt only at server start: a hotload that recreates the system would forget it until restart.
	/// </summary>
	readonly HashSet<string> issued = new( StringComparer.Ordinal );

	public CidSystem( Scene scene ) : base( scene )
	{
	}

	public int IssuedCount => issued.Count;

	/// <summary>
	/// The CID of a character, or null if it has none.
	/// </summary>
	public static string? GetCid( CharacterRecord character )
	{
		return character.Data.TryGetValue( DataKey, out var cid ) && !string.IsNullOrEmpty( cid ) ? cid : null;
	}

	void ICharacterHooks.OnCharacterIndexed( CharacterRecord character )
	{
		if ( GetCid( character ) is { } cid )
			issued.Add( cid );
	}

	void ICharacterHooks.OnCharacterCreated( AccountSession account, CharacterRecord character )
	{
		IssueIfEligible( account, character );
	}

	/// <summary>
	/// Catch-up for characters created before their faction issued CIDs (saved right after the hook).
	/// </summary>
	void ICharacterHooks.OnCharacterLoaded( AccountSession account, CharacterRecord character )
	{
		IssueIfEligible( account, character );
	}

	void ICharacterHooks.OnCharacterFactionChanged( AccountSession account, CharacterRecord character, string previousFaction )
	{
		IssueIfEligible( account, character );
	}

	void IssueIfEligible( AccountSession account, CharacterRecord character )
	{
		if ( GetCid( character ) is not null )
			return;

		var server = Scene.Get<NexusServer>();
		var faction = server?.Factions?.Get( character.Faction );
		if ( server is null || faction is null || !faction.HasTag( FactionTag ) )
			return;

		var cid = Generate( Game.Random );
		if ( cid is null )
		{
			server.Logger?.Write( "hl2.cid.exhausted", $"No CID left for {character.Name}: all {MaxExclusive - Min} numbers are taken" );
			return;
		}

		character.Data[DataKey] = cid;
		issued.Add( cid );

		server.Logger?.Write( "hl2.cid.issued", $"CID {cid} issued to {character.Name}",
			new LogActor { SteamId = character.OwnerSteamId, CharacterId = character.Id, Name = character.Name },
			payload: new Dictionary<string, object?> { ["cid"] = cid, ["faction"] = character.Faction } );

		server.Notify( account.Connection, "hl2.cid.issued", new() { ["Cid"] = cid } );
	}

	/// <summary>
	/// A 5-digit number not issued yet, or null if none is left. Random first, so numbers say nothing
	/// about creation order; then a scan once the range gets crowded.
	/// </summary>
	public string? Generate( Random random )
	{
		for ( var i = 0; i < RandomAttempts; i++ )
		{
			var candidate = random.Next( Min, MaxExclusive ).ToString( System.Globalization.CultureInfo.InvariantCulture );
			if ( !issued.Contains( candidate ) )
				return candidate;
		}

		var start = random.Next( Min, MaxExclusive );
		for ( var offset = 0; offset < MaxExclusive - Min; offset++ )
		{
			var number = Min + (start - Min + offset) % (MaxExclusive - Min);
			var candidate = number.ToString( System.Globalization.CultureInfo.InvariantCulture );
			if ( !issued.Contains( candidate ) )
				return candidate;
		}

		return null;
	}
}
