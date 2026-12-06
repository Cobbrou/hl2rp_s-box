#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Inventory;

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
	/// Every character of an account, in any status. Unreadable documents are reported in the result, not thrown.
	/// </summary>
	Task<CharacterLoadResult> LoadCharacters( ulong steamId );

	/// <summary>
	/// Every character of every account, e.g. to build the name index at startup. Unreadable documents are reported, not thrown.
	/// </summary>
	Task<CharacterLoadResult> LoadAllCharacters();

	Task SaveCharacter( CharacterRecord character );

	/// <summary>
	/// Load a persisted inventory by ID, or null if none exists yet. Throws if the file exists but can't be read.
	/// </summary>
	Task<InventoryRecord?> LoadInventory( Guid inventoryId );

	Task SaveInventory( InventoryRecord inventory );

	/// <summary>
	/// Load the persisted state for a map (world containers, doors, alert level…), or null if none exists yet.
	/// </summary>
	Task<WorldStateRecord?> LoadWorldState( string mapId );

	Task SaveWorldState( WorldStateRecord state );

	/// <summary>
	/// Load the server ban list, or null if there is none yet. Throws if the document exists but can't be read.
	/// </summary>
	Task<BanListRecord?> LoadBans();

	Task SaveBans( BanListRecord bans );

	/// <summary>
	/// Append a structured log entry (JSONL with the file provider).
	/// </summary>
	Task AppendLog( LogEntry entry );

	/// <summary>
	/// Load a schema-defined JSON document from a named collection (e.g. <c>datafiles</c>), or null if missing.
	/// </summary>
	Task<string?> LoadCustomDocument( string collection, string id );

	/// <summary>
	/// Save a schema-defined JSON document into a named collection.
	/// </summary>
	Task SaveCustomDocument( string collection, string id, string json );

	/// <summary>
	/// Load every JSON document stored in a named collection.
	/// </summary>
	Task<IReadOnlyList<(string Id, string Json)>> LoadAllCustomDocuments( string collection );

	/// <summary>
	/// Delete a schema-defined JSON document from a named collection. Returns true if it existed.
	/// </summary>
	Task<bool> DeleteCustomDocument( string collection, string id );
}
