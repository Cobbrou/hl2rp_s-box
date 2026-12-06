#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Factions;
using Nexus.Persistence;
using Nexus.Player;

namespace Nexus.Characters;

/// <summary>
/// Creates, lists, deletes, loads and saves characters (docs/04-mecaniques.md §1). Host only.
/// Owns which character each connection is playing, and spawns the pawn when one is picked.
/// </summary>
public sealed class CharacterService
{
	readonly IPersistenceProvider persistence;
	readonly NexusLogger logger;
	readonly FactionRegistry factions;
	readonly CharacterSettings rules;
	readonly PawnService pawns;
	readonly Func<IEnumerable<ICharacterHooks>> hooks;
	readonly Func<string> currentMap;

	/// <summary>
	/// Characters of each account with at least one open session. Several local instances share a SteamID.
	/// </summary>
	readonly Dictionary<ulong, List<CharacterRecord>> byAccount = new();
	readonly Dictionary<ulong, int> openSessions = new();

	/// <summary>
	/// Character being played, by connection ID.
	/// </summary>
	readonly Dictionary<Guid, CharacterRecord> active = new();

	/// <summary>
	/// <see cref="CharacterValidator.NameKey"/> → owner, for every character whose name is reserved.
	/// </summary>
	readonly Dictionary<string, Guid> names = new( StringComparer.Ordinal );

	public CharacterService( IPersistenceProvider persistence, NexusLogger logger, FactionRegistry factions, CharacterSettings rules,
		PawnService pawns, Func<IEnumerable<ICharacterHooks>> hooks, Func<string> currentMap )
	{
		this.persistence = persistence;
		this.logger = logger;
		this.factions = factions;
		this.rules = rules;
		this.pawns = pawns;
		this.hooks = hooks;
		this.currentMap = currentMap;
	}

	public CharacterSettings Rules => rules;
	TimeSpan Grace => TimeSpan.FromDays( rules.DeleteGraceDays );

	/// <summary>
	/// Optional host callback invoked when a brand-new character record is constructed, before hooks and save.
	/// </summary>
	public Action<CharacterRecord>? OnCreatedInitialize { get; set; }

	/// <summary>
	/// Health given to a character loaded with 0 health (saved while dead). Set from the <c>death</c> config.
	/// </summary>
	public float ReviveHealth { get; set; } = 100f;

	/// <summary>
	/// Read every character once to know which names are taken. Unreadable documents are logged and skipped.
	/// </summary>
	public async Task LoadNameIndex()
	{
		var result = await persistence.LoadAllCharacters();
		ReportErrors( result, null );

		var now = DateTime.UtcNow;
		var listeners = hooks().ToList();
		foreach ( var character in result.Characters )
		{
			if ( ReservesName( character, now ) )
				names[CharacterValidator.NameKey( character.Name )] = character.Id;

			foreach ( var hook in listeners )
			{
				hook.OnCharacterIndexed( character );
			}
		}
	}

	/// <summary>
	/// A name stays taken while its character is active, archived, or deleted but restorable.
	/// </summary>
	bool ReservesName( CharacterRecord character, DateTime now )
	{
		return character.Status != CharacterStatus.Deleted || character.IsRestorable( now, Grace );
	}

	bool IsNameTaken( string name, Guid? except = null )
	{
		return names.TryGetValue( CharacterValidator.NameKey( name ), out var owner ) && owner != except;
	}

	/// <summary>
	/// Load the characters of a player who just joined. Call once per session, after the account is open.
	/// </summary>
	public async Task OpenAccount( AccountSession session )
	{
		var steamId = session.Account.SteamId;
		openSessions[steamId] = openSessions.GetValueOrDefault( steamId ) + 1;

		if ( byAccount.ContainsKey( steamId ) )
			return;

		var result = await persistence.LoadCharacters( steamId );
		ReportErrors( result, LogActor.FromConnection( session.Connection ) );

		// Another session of the same account may have loaded it while we awaited.
		byAccount.TryAdd( steamId, result.Characters );
	}

	/// <summary>
	/// The player left: stop their character (saving it) and forget the account's list if no session uses it.
	/// </summary>
	public async Task CloseAccount( AccountSession session )
	{
		await Unload( session );

		var steamId = session.Account.SteamId;
		var remaining = openSessions.GetValueOrDefault( steamId ) - 1;
		if ( remaining > 0 )
		{
			openSessions[steamId] = remaining;
			return;
		}

		openSessions.Remove( steamId );
		byAccount.Remove( steamId );
	}

	List<CharacterRecord> Owned( AccountSession session )
	{
		return byAccount.TryGetValue( session.Account.SteamId, out var list ) ? list : new List<CharacterRecord>();
	}

	/// <summary>
	/// Characters shown in the menu: active ones and deleted ones that can still be restored.
	/// </summary>
	public IReadOnlyList<CharacterRecord> GetListed( AccountSession session )
	{
		var now = DateTime.UtcNow;
		return Owned( session )
			.Where( c => c.IsListed( now, Grace ) )
			.OrderByDescending( c => c.LastPlayedAt ?? c.CreatedAt )
			.ToList();
	}

	public CharacterRecord? GetActive( Connection connection )
	{
		return active.TryGetValue( connection.Id, out var character ) ? character : null;
	}

	/// <summary>
	/// Every connection currently playing a character.
	/// </summary>
	public IEnumerable<(Guid ConnectionId, CharacterRecord Character)> Active => active.Select( p => (p.Key, p.Value) );

	/// <summary>
	/// Bumped whenever who plays what changes (load, unload, faction change), e.g. to resend known names.
	/// </summary>
	public int RosterVersion { get; private set; }

	/// <summary>
	/// Optional async lifecycle callbacks wired by <see cref="NexusServer"/> for framework services (e.g. inventory).
	/// </summary>
	public Func<AccountSession, CharacterRecord, Task>? OnLoadedAsync { get; set; }
	public Func<AccountSession, CharacterRecord, Task>? OnUnloadedAsync { get; set; }

	/// <summary>
	/// Staff changed a character's faction or class; runs after the hooks, before the save (e.g. starting kits).
	/// </summary>
	public Func<CharacterRecord, Task>? OnAssignmentChangedAsync { get; set; }

	int UsedSlots( AccountSession session )
	{
		return Owned( session ).Count( c => c.Status == CharacterStatus.Active );
	}

	public int FreeSlots( AccountSession session ) => Math.Max( 0, session.Account.CharacterSlots - UsedSlots( session ) );

	public bool IsWhitelisted( AccountSession session, FactionDefinition faction )
	{
		return !faction.RequiresWhitelist
			|| session.Account.Whitelists.Any( w => string.Equals( w.Faction, faction.Id, StringComparison.OrdinalIgnoreCase ) );
	}

	/// <summary>
	/// Error key if the account can't have one more character in <paramref name="faction"/>, else null.
	/// </summary>
	public string? CheckFactionAccess( AccountSession session, FactionDefinition faction )
	{
		if ( !IsWhitelisted( session, faction ) )
			return "err.character.not_whitelisted";

		return FactionLimitReached( session, faction ) ? "err.character.faction_limit" : null;
	}

	bool FactionLimitReached( AccountSession session, FactionDefinition faction )
	{
		if ( faction.MaxCharactersPerAccount <= 0 )
			return false;

		var inFaction = Owned( session ).Count( c => c.Status == CharacterStatus.Active
			&& string.Equals( c.Faction, faction.Id, StringComparison.OrdinalIgnoreCase ) );
		return inFaction >= faction.MaxCharactersPerAccount;
	}

	/// <summary>
	/// Error key if the account can't play <paramref name="character"/> right now, else null.
	/// A revoked whitelist locks the character without changing it.
	/// </summary>
	public string? CheckPlayable( AccountSession session, CharacterRecord character )
	{
		if ( character.Status != CharacterStatus.Active )
			return character.Status == CharacterStatus.Deleted ? "err.character.deleted" : "err.character.archived";

		var faction = factions.Get( character.Faction );
		if ( faction is null )
			return "err.character.faction_missing";

		if ( !IsWhitelisted( session, faction ) )
			return "err.character.locked";

		if ( active.Any( p => p.Value.Id == character.Id && p.Key != session.Connection.Id ) )
			return "err.character.in_use";

		return null;
	}

	/// <summary>
	/// What the character menu of <paramref name="session"/> shows. Private to that player.
	/// </summary>
	public CharacterMenuState BuildMenuState( AccountSession session )
	{
		var now = DateTime.UtcNow;
		var state = new CharacterMenuState
		{
			Slots = session.Account.CharacterSlots,
			FreeSlots = FreeSlots( session ),
			ActiveCharacterId = GetActive( session.Connection )?.Id,
			Rules = rules
		};

		foreach ( var character in GetListed( session ) )
		{
			var deleted = character.Status == CharacterStatus.Deleted;
			state.Characters.Add( new CharacterSummary
			{
				Id = character.Id,
				Name = DisplayName( character ),
				Description = character.Description,
				Faction = character.Faction,
				Rank = character.Rank,
				Model = character.Model,
				LastPlayedAt = character.LastPlayedAt,
				IsDeleted = deleted,
				RestorableUntil = deleted ? character.DeletedAt + Grace : null,
				LockReason = deleted ? null : CheckPlayable( session, character )
			} );
		}

		foreach ( var faction in factions.All )
		{
			state.Factions.Add( new FactionOption { Id = faction.Id, DeniedReason = CheckFactionAccess( session, faction ) } );
		}

		return state;
	}

	public async Task<CharacterResult> Create( AccountSession session, CharacterCreateRequest request )
	{
		request.Name = CharacterValidator.NormalizeName( request.Name );
		request.Description = CharacterValidator.NormalizeText( request.Description );
		request.Background = CharacterValidator.NormalizeText( request.Background );
		var limits = CharacterValidator.LimitArgs( rules );

		var error = CharacterValidator.CheckName( request.Name, rules ) ?? CharacterValidator.CheckDetails( request, rules );
		if ( error is not null )
			return CharacterResult.Fail( error, limits );

		var faction = factions.Get( request.Faction );
		if ( faction is null )
			return CharacterResult.Fail( "err.character.faction_missing" );

		if ( FreeSlots( session ) <= 0 )
			return CharacterResult.Fail( "err.character.no_slot", new() { ["Slots"] = session.Account.CharacterSlots.ToString() } );

		error = CheckFactionAccess( session, faction );
		if ( error is not null )
			return CharacterResult.Fail( error, new() { ["Max"] = faction.MaxCharactersPerAccount.ToString() } );

		if ( !faction.OffersModel( request.Model ) )
			return CharacterResult.Fail( "err.character.bad_model" );

		if ( IsNameTaken( request.Name ) )
			return CharacterResult.Fail( "err.character.name_taken" );

		foreach ( var hook in hooks() )
		{
			error = hook.CanCreateCharacter( session, request );
			if ( error is not null )
				return CharacterResult.Fail( error );
		}

		var now = DateTime.UtcNow;
		var character = new CharacterRecord
		{
			OwnerSteamId = session.Account.SteamId,
			Name = request.Name,
			Description = request.Description,
			Age = request.Age,
			HeightCm = request.HeightCm,
			Background = request.Background,
			Model = request.Model,
			Faction = faction.Id,
			Rank = faction.GetLowestRank()?.Id,
			CreatedAt = now
		};

		OnCreatedInitialize?.Invoke( character );

		foreach ( var hook in hooks() )
		{
			hook.OnCharacterCreated( session, character );
		}

		// Reserve synchronously, so a second request can't pass the same checks while we save.
		var nameKey = CharacterValidator.NameKey( character.Name );
		names[nameKey] = character.Id;
		Owned( session ).Add( character );

		if ( !await Save( character ) )
		{
			names.Remove( nameKey );
			Owned( session ).Remove( character );
			return CharacterResult.Fail( "err.generic" );
		}

		logger.Write( "character.created", $"{session.Connection.Name} created {character.Name} ({faction.Id})", Actor( session, character ),
			payload: new Dictionary<string, object?> { ["faction"] = faction.Id, ["model"] = character.Model } );

		return CharacterResult.Success( character, "ui.character.created", new() { ["Name"] = character.Name } );
	}

	public async Task<CharacterResult> Delete( AccountSession session, Guid characterId )
	{
		var character = Owned( session ).FirstOrDefault( c => c.Id == characterId );
		if ( character is null || character.Status != CharacterStatus.Active )
			return CharacterResult.Fail( "err.character.not_found" );

		if ( active.Values.Any( c => c.Id == characterId ) )
			return CharacterResult.Fail( "err.character.in_use" );

		character.Status = CharacterStatus.Deleted;
		character.DeletedAt = DateTime.UtcNow;

		if ( !await Save( character ) )
		{
			character.Status = CharacterStatus.Active;
			character.DeletedAt = null;
			return CharacterResult.Fail( "err.generic" );
		}

		logger.Write( "character.deleted", $"{session.Connection.Name} deleted {character.Name}", Actor( session, character ) );
		return CharacterResult.Success( character, "ui.character.deleted", new() { ["Name"] = character.Name, ["Days"] = rules.DeleteGraceDays.ToString() } );
	}

	public async Task<CharacterResult> Restore( AccountSession session, Guid characterId )
	{
		var character = Owned( session ).FirstOrDefault( c => c.Id == characterId );
		if ( character is null || !character.IsRestorable( DateTime.UtcNow, Grace ) )
			return CharacterResult.Fail( "err.character.not_found" );

		if ( FreeSlots( session ) <= 0 )
			return CharacterResult.Fail( "err.character.no_slot", new() { ["Slots"] = session.Account.CharacterSlots.ToString() } );

		// A restored character still needs a free place in its faction; a missing whitelist only locks it.
		var faction = factions.Get( character.Faction );
		if ( faction is not null && FactionLimitReached( session, faction ) )
			return CharacterResult.Fail( "err.character.faction_limit", new() { ["Max"] = faction.MaxCharactersPerAccount.ToString() } );

		var deletedAt = character.DeletedAt;
		character.Status = CharacterStatus.Active;
		character.DeletedAt = null;

		if ( !await Save( character ) )
		{
			character.Status = CharacterStatus.Deleted;
			character.DeletedAt = deletedAt;
			return CharacterResult.Fail( "err.generic" );
		}

		logger.Write( "character.restored", $"{session.Connection.Name} restored {character.Name}", Actor( session, character ) );
		return CharacterResult.Success( character, "ui.character.restored", new() { ["Name"] = character.Name } );
	}

	/// <summary>
	/// Start playing a character: spawn the pawn at the saved position (same map) or at a spawn point of its
	/// faction (<paramref name="findSpawn"/>). Stops the current character first.
	/// </summary>
	public async Task<CharacterResult> Load( AccountSession session, Guid characterId, GameObject? prefab, Func<CharacterRecord, Transform> findSpawn )
	{
		var character = Owned( session ).FirstOrDefault( c => c.Id == characterId );
		if ( character is null )
			return CharacterResult.Fail( "err.character.not_found" );

		var error = CheckPlayable( session, character );
		if ( error is not null )
			return CharacterResult.Fail( error );

		if ( !prefab.IsValid() )
		{
			logger.Write( "pawn.spawn_failed", "NexusServer has no PlayerPrefab set" );
			return CharacterResult.Fail( "err.generic" );
		}

		var current = GetActive( session.Connection );
		if ( current?.Id == character.Id )
			return CharacterResult.Fail( "err.character.already_playing" );

		if ( current is not null )
			await Unload( session );

		// Saved while dead (crash before the unload could revive it): back alive at a spawn point.
		if ( character.Health <= 0f )
		{
			character.Health = ReviveHealth;
			character.Position = null;
		}

		var spawn = character.Position is { } saved && saved.Map == currentMap()
			? new Transform( saved.ToVector(), Rotation.FromYaw( saved.Yaw ) )
			: findSpawn( character );

		var pawn = pawns.Spawn( session.Connection, prefab, spawn, p =>
		{
			p.CharacterModel = character.Model;
			p.CharacterDescription = character.Description;
		} );
		if ( pawn is null )
			return CharacterResult.Fail( "err.generic" );

		active[session.Connection.Id] = character;
		RosterVersion++;
		character.LastPlayedAt = DateTime.UtcNow;

		foreach ( var hook in hooks() )
		{
			hook.OnCharacterLoaded( session, character );
		}

		if ( OnLoadedAsync is not null )
			await OnLoadedAsync( session, character );

		await Save( character );
		logger.Write( "character.loaded", $"{session.Connection.Name} is playing {character.Name}", Actor( session, character ) );
		return CharacterResult.Success( character );
	}

	/// <summary>
	/// Stop playing: remember the position, save, remove the pawn. Back to the character menu.
	/// Does nothing if no character is being played.
	/// </summary>
	public async Task Unload( AccountSession session )
	{
		if ( !active.Remove( session.Connection.Id, out var character ) )
			return;

		RosterVersion++;

		CapturePosition( session.Connection, character );
		pawns.Despawn( session.Connection );

		foreach ( var hook in hooks() )
		{
			hook.OnCharacterUnloaded( session, character );
		}

		if ( OnUnloadedAsync is not null )
			await OnUnloadedAsync( session, character );

		await Save( character );
		logger.Write( "character.unloaded", $"{session.Connection.Name} stopped playing {character.Name}", Actor( session, character ) );
	}

	/// <summary>
	/// Staff permakill (docs/04-mecaniques.md §1.3): the character played by <paramref name="session"/> is
	/// archived, never playable again, and its record kept for history. The player goes back to the menu.
	/// </summary>
	public async Task<CharacterResult> Archive( AccountSession session, string reason, LogActor issuer )
	{
		var character = GetActive( session.Connection );
		if ( character is null )
			return CharacterResult.Fail( "err.command.target_no_character", new() { ["Name"] = session.Connection.Name } );

		// Archived before the (async) unload, so the player can't pick it again meanwhile. Unload saves it.
		character.Status = CharacterStatus.Archived;
		character.ArchivedAt = DateTime.UtcNow;
		character.ArchiveReason = reason;
		await Unload( session );

		logger.Write( "admin.character.pk", $"{character.Name} permakilled: {reason}", issuer, CharacterActor( character ),
			new Dictionary<string, object?> { ["reason"] = reason, ["faction"] = character.Faction } );
		return CharacterResult.Success( character, "cmd.pk.done", new() { ["Name"] = character.Name, ["Reason"] = reason } );
	}

	/// <summary>
	/// Staff change of faction (docs/03-factions-classes.md §5, option B). Resets rank to the lowest and class
	/// to none, and switches to the new faction's first model if the current one isn't offered.
	/// </summary>
	public async Task<CharacterResult> SetFaction( AccountSession session, FactionDefinition faction, LogActor? issuer )
	{
		var character = GetActive( session.Connection );
		if ( character is null )
			return CharacterResult.Fail( "err.command.target_no_character", new() { ["Name"] = session.Connection.Name } );

		if ( string.Equals( character.Faction, faction.Id, StringComparison.OrdinalIgnoreCase ) )
			return CharacterResult.Fail( "err.character.same_value" );

		// Same rules as creation: whitelist, then the per-account limit (the character isn't counted in the new faction yet).
		if ( !IsWhitelisted( session, faction ) )
			return CharacterResult.Fail( "err.character.target_not_whitelisted", new() { ["Name"] = session.Connection.Name, ["Faction"] = faction.DisplayName } );
		if ( FactionLimitReached( session, faction ) )
			return CharacterResult.Fail( "err.character.faction_limit", new() { ["Max"] = faction.MaxCharactersPerAccount.ToString() } );

		var previous = character.Faction;
		character.Faction = faction.Id;
		character.Rank = faction.GetLowestRank()?.Id;
		character.Class = null;

		if ( !faction.OffersModel( character.Model ) && faction.Models.FirstOrDefault( m => m is not null ) is { } model )
		{
			character.Model = model.ResourcePath;
			ApplyModel( character );
		}

		RosterVersion++;

		foreach ( var hook in hooks() )
		{
			hook.OnCharacterFactionChanged( session, character, previous );
		}

		if ( OnAssignmentChangedAsync is not null )
			await OnAssignmentChangedAsync( character );

		await Save( character );
		logger.Write( "admin.character.faction", $"{character.Name}: faction {previous} -> {faction.Id}", issuer, CharacterActor( character ),
			new Dictionary<string, object?> { ["from"] = previous, ["to"] = faction.Id } );
		return CharacterResult.Success( character, "cmd.setfaction.done", new() { ["Name"] = character.Name, ["Faction"] = faction.DisplayName } );
	}

	/// <summary>
	/// Staff change of rank. <paramref name="rankId"/> must exist in the character's faction.
	/// </summary>
	public async Task<CharacterResult> SetRank( CharacterRecord character, string rankId, LogActor? issuer )
	{
		var faction = factions.Get( character.Faction );
		var rank = faction?.FindRank( rankId );
		if ( faction is null || rank is null )
			return CharacterResult.Fail( "err.character.unknown_rank", new() { ["Value"] = rankId, ["Values"] = string.Join( ", ", faction?.Ranks.OrderBy( r => r.Order ).Select( r => r.Id ) ?? Enumerable.Empty<string>() ) } );

		await ApplyRank( character, rank, issuer, "admin.character.rank" );
		return CharacterResult.Success( character, "cmd.setrank.done", new() { ["Name"] = DisplayName( character ), ["Rank"] = rank.DisplayName } );
	}

	/// <summary>
	/// In-character promotion or demotion of <paramref name="target"/> by <paramref name="issuer"/>, one rank at a time,
	/// within the authority of the issuer's rank (<see cref="RankPromotion"/>). Both must play a character of the same faction.
	/// </summary>
	public async Task<CharacterResult> ChangeRankInCharacter( CharacterRecord issuer, CharacterRecord target, bool promote, LogActor issuerActor )
	{
		if ( issuer.Id == target.Id )
			return CharacterResult.Fail( "err.promote.self" );

		var faction = factions.Get( issuer.Faction );
		if ( faction is null || !string.Equals( issuer.Faction, target.Faction, StringComparison.OrdinalIgnoreCase ) )
			return CharacterResult.Fail( "err.promote.other_faction" );

		var change = RankPromotion.Evaluate( faction.Ranks, issuer.Rank, target.Rank, promote );
		if ( change.NewRank is null )
			return CharacterResult.Fail( change.ErrorKey ?? "err.generic" );

		await ApplyRank( target, change.NewRank, issuerActor, promote ? "character.rank.promoted" : "character.rank.demoted" );
		return CharacterResult.Success( target, promote ? "cmd.promote.done" : "cmd.demote.done", new() { ["Rank"] = change.NewRank.DisplayName } );
	}

	async Task ApplyRank( CharacterRecord character, RankDefinition rank, LogActor? issuer, string logType )
	{
		var previous = character.Rank;
		character.Rank = rank.Id;
		foreach ( var hook in hooks() )
		{
			hook.OnCharacterRankChanged( character, previous );
		}
		RosterVersion++;
		await Save( character );
		logger.Write( logType, $"{character.Name}: rank {previous ?? "-"} -> {rank.Id}", issuer, CharacterActor( character ),
			new Dictionary<string, object?> { ["from"] = previous, ["to"] = rank.Id } );
	}

	/// <summary>
	/// Staff change of class. <paramref name="classId"/> must exist in the character's faction; null removes the class.
	/// </summary>
	public async Task<CharacterResult> SetClass( CharacterRecord character, string? classId, LogActor? issuer )
	{
		var faction = factions.Get( character.Faction );
		ClassDefinition? characterClass = null;
		if ( classId is not null )
		{
			characterClass = faction?.FindClass( classId );
			if ( characterClass is null )
				return CharacterResult.Fail( "err.character.unknown_class", new() { ["Value"] = classId, ["Values"] = string.Join( ", ", faction?.Classes.Select( c => c.Id ) ?? Enumerable.Empty<string>() ) } );
		}

		var previous = character.Class;
		character.Class = characterClass?.Id;

		// A class may offer its own models: keep the current one only if it is still allowed.
		var models = characterClass is not null && characterClass.Models.Any( m => m is not null ) ? characterClass.Models : faction?.Models;
		var allowed = models?.Where( m => m is not null ).ToList() ?? new List<Model>();
		if ( allowed.Count > 0 && !allowed.Any( m => string.Equals( m.ResourcePath, character.Model, StringComparison.OrdinalIgnoreCase ) ) )
		{
			character.Model = allowed[0].ResourcePath;
			ApplyModel( character );
		}

		foreach ( var hook in hooks() )
		{
			hook.OnCharacterClassChanged( character, previous );
		}
		RosterVersion++;

		if ( OnAssignmentChangedAsync is not null )
			await OnAssignmentChangedAsync( character );

		await Save( character );
		logger.Write( "admin.character.class", $"{character.Name}: class {previous ?? "-"} -> {character.Class ?? "-"}", issuer, CharacterActor( character ),
			new Dictionary<string, object?> { ["from"] = previous, ["to"] = character.Class } );
		return CharacterResult.Success( character, "cmd.setclass.done", new() { ["Name"] = DisplayName( character ), ["Class"] = characterClass?.DisplayName ?? "#ui.character.no_class" } );
	}

	/// <summary>
	/// Staff correction of a character's name: same rules as creation (characters, length, uniqueness).
	/// Players currently playing who knew the old real name now know the new one; offline characters keep it.
	/// </summary>
	public async Task<CharacterResult> Rename( CharacterRecord character, string name, LogActor? issuer )
	{
		name = CharacterValidator.NormalizeName( name );
		var error = CharacterValidator.CheckName( name, rules );
		if ( error is not null )
			return CharacterResult.Fail( error, CharacterValidator.LimitArgs( rules ) );

		if ( name == character.Name )
			return CharacterResult.Fail( "err.character.same_value" );

		if ( IsNameTaken( name, character.Id ) )
			return CharacterResult.Fail( "err.character.name_taken" );

		var previous = character.Name;
		names.Remove( CharacterValidator.NameKey( previous ) );
		names[CharacterValidator.NameKey( name )] = character.Id;
		character.Name = name;

		// Only the real name is corrected: a false name given on introduction stays what it was.
		foreach ( var viewer in active.Values.Where( v => v != character ).ToList() )
		{
			if ( viewer.Recognized.TryGetValue( character.Id, out var known ) && known == previous )
			{
				viewer.Recognized[character.Id] = name;
				await Save( viewer );
			}
		}

		RosterVersion++;
		await Save( character );
		logger.Write( "admin.character.name", $"{previous} renamed to {name}", issuer, CharacterActor( character ),
			new Dictionary<string, object?> { ["from"] = previous, ["to"] = name } );
		return CharacterResult.Success( character, "cmd.charname.done", new() { ["Old"] = previous, ["Name"] = name } );
	}

	/// <summary>
	/// Staff correction of a character's public description: same length rules as creation.
	/// </summary>
	public async Task<CharacterResult> SetDescription( CharacterRecord character, string description, LogActor? issuer )
	{
		description = CharacterValidator.NormalizeText( description );
		if ( description.Length < rules.DescriptionMinLength || description.Length > rules.DescriptionMaxLength )
			return CharacterResult.Fail( "err.character.description_length", CharacterValidator.LimitArgs( rules ) );

		if ( description == character.Description )
			return CharacterResult.Fail( "err.character.same_value" );

		var previous = character.Description;
		character.Description = description;
		foreach ( var (connectionId, playing) in active )
		{
			if ( playing == character && pawns.Get( connectionId ) is { } pawn )
				pawn.CharacterDescription = description;
		}

		await Save( character );
		logger.Write( "admin.character.description", $"{character.Name}: description changed", issuer, CharacterActor( character ),
			new Dictionary<string, object?> { ["from"] = previous, ["to"] = description } );
		return CharacterResult.Success( character, "cmd.chardesc.done", new() { ["Name"] = character.Name } );
	}

	/// <summary>
	/// Display name shown in recognition, chat and menus: asks <see cref="ICharacterHooks.GetDisplayName"/> first,
	/// falling back to <see cref="CharacterRecord.Name"/>.
	/// </summary>
	public string DisplayName( CharacterRecord character )
	{
		foreach ( var hook in hooks() )
		{
			var custom = hook.GetDisplayName( character );
			if ( !string.IsNullOrWhiteSpace( custom ) )
				return custom;
		}

		return character.Name;
	}

	/// <summary>
	/// Force recognition lists to be recomputed and pushed on the next tick.
	/// </summary>
	public void MarkRosterDirty() => RosterVersion++;

	/// <summary>
	/// Find an active (currently played) character by its ID, returning its connection ID and record.
	/// </summary>
	public (Guid ConnectionId, CharacterRecord Character)? FindActiveById( Guid characterId )
	{
		foreach ( var (connId, ch) in active )
		{
			if ( ch.Id == characterId )
				return (connId, ch);
		}
		return null;
	}

	/// <summary>
	/// After a whitelist change: send back to the menu every session of this account playing a character
	/// it may no longer play. Returns those sessions.
	/// </summary>
	public async Task<List<AccountSession>> EnforcePlayable( IEnumerable<AccountSession> sessions )
	{
		var kicked = new List<AccountSession>();
		foreach ( var session in sessions.ToList() )
		{
			var character = GetActive( session.Connection );
			if ( character is null || CheckPlayable( session, character ) is null )
				continue;

			await Unload( session );
			kicked.Add( session );
		}
		return kicked;
	}

	void ApplyModel( CharacterRecord character )
	{
		foreach ( var (connectionId, playing) in active )
		{
			if ( playing == character && pawns.Get( connectionId ) is { } pawn )
				pawn.CharacterModel = character.Model;
		}
	}

	static LogActor CharacterActor( CharacterRecord character ) => new()
	{
		SteamId = character.OwnerSteamId,
		CharacterId = character.Id,
		Name = character.Name
	};

	/// <summary>
	/// Copy every live pawn's position into its character. Cheap; call it often, so a pawn the engine
	/// removed on disconnect still leaves a recent position behind.
	/// </summary>
	public void CapturePositions()
	{
		foreach ( var (connectionId, character) in active )
		{
			var pawn = pawns.Get( connectionId );
			if ( pawn is not null )
				character.Position = PositionOf( pawn );
		}
	}

	void CapturePosition( Connection connection, CharacterRecord character )
	{
		var pawn = pawns.Get( connection );
		if ( pawn is not null )
			character.Position = PositionOf( pawn );
	}

	CharacterPosition PositionOf( NexusPawn pawn )
	{
		var position = pawn.WorldPosition;
		return new CharacterPosition
		{
			Map = currentMap(),
			X = position.x,
			Y = position.y,
			Z = position.z,
			Yaw = pawn.FacingYaw
		};
	}

	/// <summary>
	/// Save every character being played (autosave, shutdown).
	/// </summary>
	public async Task SaveActive()
	{
		CapturePositions();
		foreach ( var character in active.Values.ToList() )
		{
			await Save( character );
		}
	}

	async Task<bool> Save( CharacterRecord character )
	{
		try
		{
			await persistence.SaveCharacter( character );
			return true;
		}
		catch ( Exception e )
		{
			logger.Write( "character.save_failed", $"Could not save character {character.Id}: {e.Message}",
				new LogActor { SteamId = character.OwnerSteamId, CharacterId = character.Id, Name = character.Name } );
			return false;
		}
	}

	void ReportErrors( CharacterLoadResult result, LogActor? actor )
	{
		foreach ( var error in result.Errors )
		{
			logger.Write( "character.load_failed", $"Unreadable character, left untouched: {error}", actor );
		}
	}

	static LogActor Actor( AccountSession session, CharacterRecord character ) => new()
	{
		SteamId = session.Account.SteamId,
		CharacterId = character.Id,
		Name = session.Connection.Name
	};
}
