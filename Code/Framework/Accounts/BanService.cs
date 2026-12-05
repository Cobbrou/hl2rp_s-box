#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Persistence;

namespace Nexus.Accounts;

/// <summary>
/// Keeps the ban list in memory so connections can be checked synchronously. Host only.
/// </summary>
public sealed class BanService
{
	readonly IPersistenceProvider persistence;
	readonly NexusLogger logger;
	BanListRecord bans = new();

	public BanService( IPersistenceProvider persistence, NexusLogger logger )
	{
		this.persistence = persistence;
		this.logger = logger;
	}

	/// <summary>
	/// False until <see cref="Load"/> succeeded. Connections must be refused while false (fail closed).
	/// </summary>
	public bool IsLoaded { get; private set; }

	public async Task Load()
	{
		bans = await persistence.LoadBans() ?? new BanListRecord();
		IsLoaded = true;
	}

	public BanRecord? FindActiveBan( ulong steamId, DateTime now )
	{
		return bans.Bans
			.Where( b => b.SteamId == steamId && b.IsActive( now ) )
			.OrderByDescending( b => b.ExpiresAt ?? DateTime.MaxValue )
			.FirstOrDefault();
	}

	/// <summary>
	/// Ban a SteamID. A null <paramref name="duration"/> is permanent. Does not kick: the caller does.
	/// </summary>
	public async Task<BanRecord> Ban( ulong steamId, string reason, TimeSpan? duration, LogActor? issuer )
	{
		var now = DateTime.UtcNow;
		var ban = new BanRecord
		{
			SteamId = steamId,
			Reason = reason,
			BannedBy = issuer?.SteamId,
			CreatedAt = now,
			ExpiresAt = duration is null ? null : now + duration.Value
		};

		bans.Bans.Add( ban );
		await persistence.SaveBans( bans );

		logger.Write( "admin.ban", $"{steamId} banned {(duration is null ? "permanently" : $"until {ban.ExpiresAt:u}")}: {reason}",
			issuer, new LogActor { SteamId = steamId },
			new Dictionary<string, object?> { ["banId"] = ban.Id, ["reason"] = reason, ["expiresAt"] = ban.ExpiresAt } );

		return ban;
	}

	/// <summary>
	/// Lift every active ban on a SteamID. Returns false if there was none.
	/// </summary>
	public async Task<bool> Unban( ulong steamId, LogActor? issuer )
	{
		var now = DateTime.UtcNow;
		var active = bans.Bans.Where( b => b.SteamId == steamId && b.IsActive( now ) ).ToList();
		if ( active.Count == 0 )
			return false;

		foreach ( var ban in active )
		{
			ban.ExpiresAt = now;
		}

		await persistence.SaveBans( bans );

		logger.Write( "admin.unban", $"{steamId} unbanned", issuer, new LogActor { SteamId = steamId } );
		return true;
	}
}
