#nullable enable

using System.Threading.Tasks;
using Nexus.Accounts;

namespace Nexus.Persistence;

/// <summary>
/// Keeps everything in memory for the lifetime of the session. Used in demo mode (player-hosted lobby),
/// where nothing may be persisted (ADR 0002). Log entries are only printed to the console by the logger.
/// </summary>
public sealed class MemoryPersistenceProvider : IPersistenceProvider
{
	readonly Dictionary<ulong, AccountRecord> accounts = new();
	BanListRecord? bans;

	public bool IsDurable => false;

	/// <summary>
	/// No config in demo mode: defaults apply.
	/// </summary>
	public Task<ServerConfig?> LoadConfig() => Task.FromResult<ServerConfig?>( null );

	public Task SaveConfig( ServerConfig config ) => Task.CompletedTask;

	public Task<AccountRecord?> LoadAccount( ulong steamId )
	{
		return Task.FromResult( accounts.TryGetValue( steamId, out var account ) ? account : null );
	}

	public Task SaveAccount( AccountRecord account )
	{
		accounts[account.SteamId] = account;
		return Task.CompletedTask;
	}

	public Task<BanListRecord?> LoadBans() => Task.FromResult( bans );

	public Task SaveBans( BanListRecord bans )
	{
		this.bans = bans;
		return Task.CompletedTask;
	}

	public Task AppendLog( LogEntry entry ) => Task.CompletedTask;
}
