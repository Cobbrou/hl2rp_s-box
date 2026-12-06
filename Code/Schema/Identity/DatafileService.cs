#nullable enable

using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Nexus.Characters;
using Nexus.Persistence;

namespace Nexus.HL2.Identity;

/// <summary>
/// Host-only domain service owning Combine citizen datafiles (docs/04-mecaniques.md §4.2–4.3,
/// docs/06-modele-donnees.md §6). Persisted via <see cref="IPersistenceProvider"/> under collection <c>datafiles</c>.
/// Never replicated via <c>[Sync]</c>: authorized viewers receive targeted snapshots on request.
/// </summary>
public sealed class DatafileService
{
	public const string CollectionName = "datafiles";
	public const string BolFlag = "bol";
	public const string AnticitizenFlag = CivilStatusEvaluator.AnticitizenFlag;

	public const string ViewPermission = "hl2.cp.datafile.view";
	public const string EditPermission = "hl2.cp.datafile.edit";
	public const string LoyaltyPermission = "hl2.cp.loyalty.modify";
	public const string BolPermission = "hl2.cp.bol.manage";
	public const string DeleteEntryPermission = "nexus.admin.datafile.delete";
	public const string AdminFallbackPermission = "nexus.admin.character.edit";

	public const int MaxEntryLength = 280;
	public const int MinLoyaltyDelta = -100;
	public const int MaxLoyaltyDelta = 100;

	static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never,
		Converters = { new JsonStringEnumConverter( JsonNamingPolicy.CamelCase ) }
	};

	readonly Dictionary<string, DatafileRecord> byCid = new( StringComparer.Ordinal );
	readonly Dictionary<Guid, string> cidByCharacter = new();

	public static bool CanView( PlayerContext ctx ) => ctx.Has( ViewPermission ) || ctx.Has( AdminFallbackPermission );
	public static bool CanEdit( PlayerContext ctx ) => ctx.Has( EditPermission ) || ctx.Has( AdminFallbackPermission );
	public static bool CanModifyLoyalty( PlayerContext ctx ) => ctx.Has( LoyaltyPermission ) || ctx.Has( AdminFallbackPermission );
	public static bool CanManageBol( PlayerContext ctx ) => ctx.Has( BolPermission ) || ctx.Has( AdminFallbackPermission );
	public static bool CanDeleteEntry( PlayerContext ctx ) => ctx.Has( DeleteEntryPermission );

	public async Task LoadAll( NexusServer server )
	{
		byCid.Clear();
		cidByCharacter.Clear();

		if ( server.Persistence is null )
			return;

		var docs = await server.Persistence.LoadAllCustomDocuments( CollectionName );
		foreach ( var (id, json) in docs )
		{
			try
			{
				var record = JsonSerializer.Deserialize<DatafileRecord>( json, JsonOptions );
				if ( record is null || string.IsNullOrWhiteSpace( record.Cid ) )
					continue;

				byCid[record.Cid] = record;
				if ( record.CharacterId != Guid.Empty )
					cidByCharacter[record.CharacterId] = record.Cid;
			}
			catch ( Exception e )
			{
				server.Logger?.Write( "datafile.load_failed", $"Unreadable datafile '{id}': {e.Message}" );
			}
		}
	}

	/// <summary>
	/// Ensure a datafile exists for <paramref name="character"/> if they carry a CID. Migrates legacy
	/// <c>hl2.loyalty</c> / <c>hl2.flags</c> data on first creation and keeps <c>Character.Data</c> in sync.
	/// </summary>
	public async Task<DatafileRecord?> EnsureForCharacter( NexusServer server, CharacterRecord character )
	{
		var cid = CidSystem.GetCid( character );
		if ( string.IsNullOrWhiteSpace( cid ) )
			return null;

		if ( byCid.TryGetValue( cid, out var existing ) )
		{
			var changed = false;
			if ( existing.CharacterId == Guid.Empty )
			{
				existing.CharacterId = character.Id;
				changed = true;
			}

			if ( !string.Equals( existing.CharacterName, character.Name, StringComparison.Ordinal ) )
			{
				existing.CharacterName = character.Name;
				changed = true;
			}

			cidByCharacter[character.Id] = cid;
			SyncToCharacter( existing, character );
			if ( changed )
				await Save( server, existing );
			return existing;
		}

		// Migrate any existing LP/flags from Character.Data on initial datafile creation.
		var initialFlags = new List<string>();
		if ( character.Data.TryGetValue( CivilStatusEvaluator.FlagsDataKey, out var rawFlags ) && !string.IsNullOrWhiteSpace( rawFlags ) )
		{
			foreach ( var f in rawFlags.Split( ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) )
				initialFlags.Add( f.ToLowerInvariant() );
		}

		var created = new DatafileRecord
		{
			Cid = cid,
			CharacterId = character.Id,
			CharacterName = character.Name,
			LoyaltyPoints = CivilStatusEvaluator.GetLoyaltyPoints( character ),
			Flags = initialFlags,
			Entries = new List<DatafileEntry>
			{
				new()
				{
					Author = "SYSTEM",
					Type = "system",
					Text = Phrase( "hl2.datafile.created", new() { ["Cid"] = cid, ["Name"] = character.Name } )
				}
			}
		};

		byCid[cid] = created;
		cidByCharacter[character.Id] = cid;
		SyncToCharacter( created, character );
		await Save( server, created );
		return created;
	}

	public DatafileRecord? GetByCid( string cid )
	{
		return string.IsNullOrWhiteSpace( cid ) ? null : byCid.GetValueOrDefault( cid.Trim() );
	}

	public DatafileRecord? GetByCharacter( Guid characterId )
	{
		return cidByCharacter.TryGetValue( characterId, out var cid ) ? GetByCid( cid ) : null;
	}

	public List<DatafileSummary> Search( string query, int limit = 25 )
	{
		var q = (query ?? "").Trim();
		IEnumerable<DatafileRecord> matches = byCid.Values;
		if ( q.Length > 0 )
		{
			matches = matches.Where( d =>
				d.Cid.Contains( q, StringComparison.OrdinalIgnoreCase )
				|| d.CharacterName.Contains( q, StringComparison.OrdinalIgnoreCase ) );
		}

		return matches
			.OrderByDescending( d => d.HasFlag( AnticitizenFlag ) )
			.ThenByDescending( d => d.HasFlag( BolFlag ) )
			.ThenBy( d => d.CharacterName, StringComparer.OrdinalIgnoreCase )
			.Take( Math.Clamp( limit, 1, 50 ) )
			.Select( ToSummary )
			.ToList();
	}

	public List<DatafileSummary> ListActiveBols()
	{
		return byCid.Values
			.Where( d => d.HasFlag( BolFlag ) || d.HasFlag( AnticitizenFlag ) )
			.OrderByDescending( d => d.HasFlag( AnticitizenFlag ) )
			.ThenBy( d => d.CharacterName, StringComparer.OrdinalIgnoreCase )
			.Select( ToSummary )
			.ToList();
	}

	public DatafileSnapshot BuildSnapshot( PlayerContext viewer, DatafileRecord record )
	{
		var status = record.ComputeStatus();
		return new DatafileSnapshot
		{
			Cid = record.Cid,
			CharacterName = record.CharacterName,
			LoyaltyPoints = record.LoyaltyPoints,
			CivilStatusKey = CivilStatusEvaluator.GetLabelKey( status ),
			CivilStatusId = status.ToString().ToLowerInvariant(),
			Flags = new List<string>( record.Flags ),
			Housing = record.Housing ?? "",
			Entries = new List<DatafileEntry>( record.Entries ),
			CanEdit = CanEdit( viewer ),
			CanModifyLoyalty = CanModifyLoyalty( viewer ),
			CanManageBol = CanManageBol( viewer ),
			CanDeleteEntry = CanDeleteEntry( viewer )
		};
	}

	public async Task<(bool Ok, string? ErrorKey, DatafileRecord? Record)> TryAddEntry(
		PlayerContext actor, string cid, string type, string rawText )
	{
		if ( !CanEdit( actor ) )
			return (false, "err.command.no_permission", null);

		var record = GetByCid( cid );
		if ( record is null )
			return (false, "err.hl2.datafile.not_found", null);

		var text = CleanText( rawText );
		if ( text.Length < 2 )
			return (false, "err.hl2.datafile.empty_text", null);
		if ( text.Length > MaxEntryLength )
			text = text[..MaxEntryLength];

		var normalizedType = string.Equals( type, "infraction", StringComparison.OrdinalIgnoreCase )
			? "infraction"
			: "note";

		var author = AuthorName( actor );
		var entry = new DatafileEntry
		{
			At = DateTime.UtcNow,
			Author = author,
			Type = normalizedType,
			Text = text
		};

		record.Entries.Add( entry );
		await Save( actor.Server, record );

		actor.Server.Logger?.Write( "datafile.entry_add",
			$"{author} added {normalizedType} to CID #{record.Cid}: {text}",
			actor.Actor,
			payload: new Dictionary<string, object?> { ["cid"] = record.Cid, ["type"] = normalizedType, ["entryId"] = entry.Id, ["text"] = text } );

		return (true, null, record);
	}

	public async Task<(bool Ok, string? ErrorKey, DatafileRecord? Record)> TryAdjustLoyalty(
		PlayerContext actor, string cid, int delta, string rawReason )
	{
		if ( !CanModifyLoyalty( actor ) )
			return (false, "err.command.no_permission", null);

		if ( delta == 0 || delta < MinLoyaltyDelta || delta > MaxLoyaltyDelta )
			return (false, "err.hl2.datafile.bad_loyalty", null);

		var record = GetByCid( cid );
		if ( record is null )
			return (false, "err.hl2.datafile.not_found", null);

		var reason = CleanText( rawReason );
		if ( reason.Length < 2 )
			return (false, "err.hl2.datafile.empty_text", null);
		if ( reason.Length > MaxEntryLength )
			reason = reason[..MaxEntryLength];

		var previous = record.LoyaltyPoints;
		record.LoyaltyPoints += delta;

		var author = AuthorName( actor );
		var sign = delta > 0 ? "+" : "";
		var entry = new DatafileEntry
		{
			At = DateTime.UtcNow,
			Author = author,
			Type = "loyalty",
			Delta = delta,
			Reason = reason,
			Text = $"{sign}{delta} PL ({previous} -> {record.LoyaltyPoints}) : {reason}"
		};
		record.Entries.Add( entry );

		await SaveAndSyncActiveCharacter( actor.Server, record );

		actor.Server.Logger?.Write( "datafile.loyalty",
			$"{author} adjusted loyalty for CID #{record.Cid} by {sign}{delta} ({previous} -> {record.LoyaltyPoints}): {reason}",
			actor.Actor,
			payload: new Dictionary<string, object?> { ["cid"] = record.Cid, ["delta"] = delta, ["total"] = record.LoyaltyPoints, ["reason"] = reason } );

		return (true, null, record);
	}

	public async Task<(bool Ok, string? ErrorKey, DatafileRecord? Record)> TryToggleFlag(
		PlayerContext actor, string cid, string flag, string rawReason )
	{
		if ( !CanManageBol( actor ) )
			return (false, "err.command.no_permission", null);

		var normalized = flag.Trim().ToLowerInvariant();
		if ( normalized != BolFlag && normalized != AnticitizenFlag )
			return (false, "err.hl2.datafile.bad_flag", null);

		var record = GetByCid( cid );
		if ( record is null )
			return (false, "err.hl2.datafile.not_found", null);

		var reason = CleanText( rawReason );
		if ( reason.Length > MaxEntryLength )
			reason = reason[..MaxEntryLength];

		var had = record.HasFlag( normalized );
		if ( had )
			record.Flags.RemoveAll( f => string.Equals( f, normalized, StringComparison.OrdinalIgnoreCase ) );
		else
			record.Flags.Add( normalized );

		var author = AuthorName( actor );
		var flagArgs = new Dictionary<string, object>
		{
			["Flag"] = Phrase( normalized == AnticitizenFlag ? "hl2.datafile.flag.anticitizen" : "hl2.datafile.flag.bol" ),
			["Reason"] = reason
		};
		var text = Phrase( (had ? "hl2.datafile.flag_removed" : "hl2.datafile.flag_set") + (string.IsNullOrEmpty( reason ) ? "" : "_reason"), flagArgs );

		record.Entries.Add( new DatafileEntry
		{
			At = DateTime.UtcNow,
			Author = author,
			Type = normalized,
			Text = text,
			Reason = string.IsNullOrEmpty( reason ) ? null : reason
		} );

		await SaveAndSyncActiveCharacter( actor.Server, record );

		actor.Server.Logger?.Write( $"datafile.{normalized}",
			$"{author} {(had ? "cleared" : "set")} {normalized} on CID #{record.Cid}: {reason}",
			actor.Actor,
			payload: new Dictionary<string, object?> { ["cid"] = record.Cid, ["active"] = !had, ["reason"] = reason } );

		return (true, null, record);
	}

	public async Task<(bool Ok, string? ErrorKey, DatafileRecord? Record)> TryDeleteEntry(
		PlayerContext actor, string cid, Guid entryId )
	{
		if ( !CanDeleteEntry( actor ) )
			return (false, "err.command.no_permission", null);

		var record = GetByCid( cid );
		if ( record is null )
			return (false, "err.hl2.datafile.not_found", null);

		var removed = record.Entries.FirstOrDefault( e => e.Id == entryId );
		if ( removed is null )
			return (false, "err.hl2.datafile.entry_not_found", null);

		record.Entries.Remove( removed );
		await Save( actor.Server, record );

		actor.Server.Logger?.Write( "datafile.entry_delete",
			$"{actor.Connection.Name} deleted datafile entry {entryId} on CID #{record.Cid}",
			actor.Actor,
			payload: new Dictionary<string, object?> { ["cid"] = record.Cid, ["entryId"] = entryId, ["deletedText"] = removed.Text } );

		return (true, null, record);
	}

	/// <summary>
	/// Record an automatic system event (e.g. ration dispensed or apartment assigned) into a citizen's datafile.
	/// </summary>
	public async Task AppendSystemEntry( NexusServer server, CharacterRecord character, string type, string text, string? housingUpdate = null, string author = "SYSTEM" )
	{
		var record = await EnsureForCharacter( server, character );
		if ( record is null )
			return;

		if ( housingUpdate is not null )
			record.Housing = housingUpdate;

		record.Entries.Add( new DatafileEntry
		{
			At = DateTime.UtcNow,
			Author = author,
			Type = type,
			Text = text
		} );

		await Save( server, record );
	}

	/// <summary>
	/// Set or clear (<paramref name="housing"/> null) the registered home of a dossier and record why, as a system entry.
	/// Works for offline characters too: the dossier is found by CID or character ID, not by the played character.
	/// </summary>
	public async Task UpdateHousing( NexusServer server, DatafileRecord record, string? housing, string text )
	{
		record.Housing = housing;
		record.Entries.Add( new DatafileEntry
		{
			At = DateTime.UtcNow,
			Author = "SYSTEM",
			Type = "housing",
			Text = text
		} );

		await Save( server, record );
	}

	async Task SaveAndSyncActiveCharacter( NexusServer server, DatafileRecord record )
	{
		await Save( server, record );

		var active = server.Characters?.FindActiveById( record.CharacterId );
		if ( active is not null )
		{
			SyncToCharacter( record, active.Value.Character );
			if ( server.Persistence is not null )
				await server.Persistence.SaveCharacter( active.Value.Character );
		}
	}

	public static void SyncToCharacter( DatafileRecord record, CharacterRecord character )
	{
		character.Data[CivilStatusEvaluator.LoyaltyDataKey] = record.LoyaltyPoints.ToString( CultureInfo.InvariantCulture );
		if ( record.Flags.Count > 0 )
			character.Data[CivilStatusEvaluator.FlagsDataKey] = string.Join( ",", record.Flags );
		else
			character.Data.Remove( CivilStatusEvaluator.FlagsDataKey );
	}

	async Task Save( NexusServer server, DatafileRecord record )
	{
		if ( server.Persistence is null )
			return;

		var json = JsonSerializer.Serialize( record, JsonOptions );
		await server.Persistence.SaveCustomDocument( CollectionName, record.Cid, json );
	}

	static DatafileSummary ToSummary( DatafileRecord d )
	{
		var status = d.ComputeStatus();
		return new DatafileSummary
		{
			Cid = d.Cid,
			CharacterName = d.CharacterName,
			LoyaltyPoints = d.LoyaltyPoints,
			CivilStatusKey = CivilStatusEvaluator.GetLabelKey( status ),
			CivilStatusId = status.ToString().ToLowerInvariant(),
			IsBol = d.HasFlag( BolFlag ),
			IsAnticitizen = d.HasFlag( AnticitizenFlag ),
			EntryCount = d.Entries.Count
		};
	}

	static string AuthorName( PlayerContext actor )
	{
		if ( actor.Character is null )
			return actor.Connection.Name;

		return actor.Server.Characters?.DisplayName( actor.Character ) ?? actor.Character.Name;
	}

	/// <summary>
	/// System entries are stored as text in the host language: the datafile is an in-world record, not UI.
	/// </summary>
	static string Phrase( string key, Dictionary<string, object>? args = null ) =>
		args is null ? Language.GetPhrase( key ) : Language.GetPhrase( key, args );

	static string CleanText( string? raw )
	{
		if ( string.IsNullOrWhiteSpace( raw ) )
			return "";

		return raw.Replace( "\r", " " ).Replace( "\n", " " ).Trim();
	}
}
