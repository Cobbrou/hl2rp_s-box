#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Persistence;

namespace Nexus.Accounts;

/// <summary>
/// Loads or creates accounts when players join, and saves them when they leave. Host only.
/// </summary>
public sealed class AccountService
{
	readonly IPersistenceProvider persistence;
	readonly NexusLogger logger;
	readonly Dictionary<Guid, AccountSession> sessions = new();

	public AccountService( IPersistenceProvider persistence, NexusLogger logger )
	{
		this.persistence = persistence;
		this.logger = logger;
	}

	public IEnumerable<AccountSession> Sessions => sessions.Values;

	public AccountSession? Get( Connection connection )
	{
		return sessions.TryGetValue( connection.Id, out var session ) ? session : null;
	}

	/// <summary>
	/// Load the player's account, creating it on first join. Returns null if the stored account
	/// could not be read: the caller must refuse the player rather than start them on a blank account.
	/// </summary>
	public async Task<AccountSession?> Open( Connection connection )
	{
		if ( sessions.TryGetValue( connection.Id, out var existing ) )
			return existing;

		ulong steamId = connection.SteamId;
		var actor = LogActor.FromConnection( connection );

		// Several local instances share a SteamID: they must share one record, or their changes would overwrite each other.
		var shared = FindOnline( steamId );
		if ( shared is not null )
		{
			var sharedSession = new AccountSession( connection, shared, DateTime.UtcNow );
			sessions[connection.Id] = sharedSession;
			logger.Write( "account.login", $"{connection.Name} ({steamId}) logged in (account already open)", actor );
			return sharedSession;
		}

		AccountRecord? account;
		try
		{
			account = await persistence.LoadAccount( steamId );
		}
		catch ( Exception e )
		{
			logger.Write( "account.load_failed", $"Could not read account {steamId}: {e.Message}", actor );
			return null;
		}

		var now = DateTime.UtcNow;
		var isNew = account is null;
		account ??= new AccountRecord { SteamId = steamId, FirstSeen = now };
		account.LastSeen = now;

		// The player may have left while we were loading.
		if ( !connection.IsActive )
		{
			await persistence.SaveAccount( account );
			return null;
		}

		await persistence.SaveAccount( account );

		var session = new AccountSession( connection, account, now );
		sessions[connection.Id] = session;

		logger.Write( isNew ? "account.created" : "account.login",
			$"{connection.Name} ({steamId}) {(isNew ? "created an account" : "logged in")}", actor );

		return session;
	}

	/// <summary>
	/// The account record of an online player, or null if nobody with this SteamID is connected.
	/// </summary>
	public AccountRecord? FindOnline( ulong steamId )
	{
		return sessions.Values.FirstOrDefault( s => s.Account.SteamId == steamId )?.Account;
	}

	/// <summary>
	/// The account of a SteamID, online or not, or null if it never joined. Throws if the stored document can't be read.
	/// </summary>
	public async Task<AccountRecord?> FindOrLoad( ulong steamId )
	{
		return FindOnline( steamId ) ?? await persistence.LoadAccount( steamId );
	}

	/// <summary>
	/// Grant or revoke a faction whitelist. Works for offline accounts (loaded, changed and saved).
	/// Logs <c>admin.whitelist.grant</c> / <c>admin.whitelist.revoke</c>.
	/// </summary>
	public async Task<WhitelistChange> SetWhitelist( ulong steamId, string factionId, bool grant, LogActor? issuer, string? note )
	{
		var account = FindOnline( steamId );
		if ( account is null )
		{
			try
			{
				account = await persistence.LoadAccount( steamId );
			}
			catch ( Exception e )
			{
				logger.Write( "account.load_failed", $"Could not read account {steamId}: {e.Message}", issuer );
				return WhitelistChange.Failed;
			}

			if ( account is null )
				return WhitelistChange.AccountNotFound;
		}

		var existing = account.Whitelists.Where( w => string.Equals( w.Faction, factionId, StringComparison.OrdinalIgnoreCase ) ).ToList();
		if ( grant && existing.Count > 0 )
			return WhitelistChange.AlreadyGranted;
		if ( !grant && existing.Count == 0 )
			return WhitelistChange.NotGranted;

		if ( grant )
		{
			account.Whitelists.Add( new WhitelistEntry
			{
				Faction = factionId,
				GrantedBy = issuer?.SteamId ?? 0UL,
				GrantedAt = DateTime.UtcNow,
				Note = string.IsNullOrWhiteSpace( note ) ? null : note
			} );
		}
		else
		{
			account.Whitelists.RemoveAll( existing.Contains );
		}

		try
		{
			await persistence.SaveAccount( account );
		}
		catch ( Exception e )
		{
			logger.Write( "account.save_failed", $"Could not save account {steamId}: {e.Message}", issuer );
			return WhitelistChange.Failed;
		}

		logger.Write( grant ? "admin.whitelist.grant" : "admin.whitelist.revoke",
			$"{steamId} {(grant ? "whitelisted for" : "removed from the whitelist of")} {factionId}", issuer, new LogActor { SteamId = steamId },
			new Dictionary<string, object?> { ["faction"] = factionId, ["note"] = note } );

		return grant ? WhitelistChange.Granted : WhitelistChange.Revoked;
	}

	/// <summary>
	/// Save and forget the player's account. Safe to call for a connection that never got a session.
	/// </summary>
	public async Task Close( Connection connection )
	{
		if ( !sessions.Remove( connection.Id, out var session ) )
			return;

		await SaveSession( session, DateTime.UtcNow );

		logger.Write( "account.logout", $"{connection.Name} ({session.Account.SteamId}) logged out", LogActor.FromConnection( connection ) );
	}

	/// <summary>
	/// Save every open account, e.g. when the server shuts down.
	/// </summary>
	public async Task SaveAll()
	{
		var now = DateTime.UtcNow;
		foreach ( var session in sessions.Values.ToList() )
		{
			await SaveSession( session, now );
		}
	}

	async Task SaveSession( AccountSession session, DateTime now )
	{
		var account = session.Account;
		var since = account.LastSeen > session.ConnectedAt ? account.LastSeen : session.ConnectedAt;
		account.PlayTimeSeconds += (long)Math.Max( 0, (now - since).TotalSeconds );
		account.LastSeen = now;

		try
		{
			await persistence.SaveAccount( account );
		}
		catch ( Exception e )
		{
			logger.Write( "account.save_failed", $"Could not save account {account.SteamId}: {e.Message}" );
		}
	}
}
