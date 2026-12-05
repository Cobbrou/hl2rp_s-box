#nullable enable

using System.Threading.Tasks;
using Nexus.Accounts;

namespace Nexus.Persistence;

/// <summary>
/// The only way the framework reads or writes persisted data (ADR 0002).
/// Host only. Implementations must never silently replace a document they failed to read.
/// </summary>
public interface IPersistenceProvider
{
	/// <summary>
	/// True if data survives a server restart. False for the in-memory demo provider.
	/// </summary>
	bool IsDurable { get; }

	/// <summary>
	/// Load the operator configuration, or null if there is none yet. Throws if it exists but can't be read.
	/// </summary>
	Task<ServerConfig?> LoadConfig();

	Task SaveConfig( ServerConfig config );

	/// <summary>
	/// Load an account, or null if it doesn't exist yet. Throws if the document exists but can't be read.
	/// </summary>
	Task<AccountRecord?> LoadAccount( ulong steamId );

	Task SaveAccount( AccountRecord account );

	/// <summary>
	/// Load the server ban list, or null if there is none yet. Throws if the document exists but can't be read.
	/// </summary>
	Task<BanListRecord?> LoadBans();

	Task SaveBans( BanListRecord bans );

	/// <summary>
	/// Append a structured log entry (JSONL with the file provider).
	/// </summary>
	Task AppendLog( LogEntry entry );
}
