#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Inventory;

namespace Nexus.Persistence;

/// <summary>
/// Keeps everything in memory for the lifetime of the session. Used in demo mode (player-hosted lobby),
/// where nothing may be persisted (ADR 0002). Log entries are only printed to the console by the logger.
/// </summary>
public sealed class MemoryPersistenceProvider : IPersistenceProvider
{
	readonly Dictionary<ulong, AccountRecord> accounts = new();
	readonly Dictionary<Guid, CharacterRecord> characters = new();
	readonly Dictionary<Guid, InventoryRecord> inventories = new();
	readonly Dictionary<string, WorldStateRecord> worldStates = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<string, Dictionary<string, string>> customDocuments = new( StringComparer.OrdinalIgnoreCase );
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

	public Task<CharacterLoadResult> LoadCharacters( ulong steamId )
	{
		var result = new CharacterLoadResult();
		result.Characters.AddRange( characters.Values.Where( c => c.OwnerSteamId == steamId ) );
		return Task.FromResult( result );
	}

	public Task<CharacterLoadResult> LoadAllCharacters()
	{
		var result = new CharacterLoadResult();
		result.Characters.AddRange( characters.Values );
		return Task.FromResult( result );
	}

	public Task SaveCharacter( CharacterRecord character )
	{
		characters[character.Id] = character;
		return Task.CompletedTask;
	}

	public Task<InventoryRecord?> LoadInventory( Guid inventoryId )
	{
		return Task.FromResult( inventories.TryGetValue( inventoryId, out var inv ) ? inv : null );
	}

	public Task SaveInventory( InventoryRecord inventory )
	{
		inventories[inventory.Id] = inventory;
		return Task.CompletedTask;
	}

	public Task<WorldStateRecord?> LoadWorldState( string mapId )
	{
		return Task.FromResult( worldStates.TryGetValue( mapId, out var state ) ? state : null );
	}

	public Task SaveWorldState( WorldStateRecord state )
	{
		worldStates[state.Map] = state;
		return Task.CompletedTask;
	}

	public Task<BanListRecord?> LoadBans() => Task.FromResult( bans );

	public Task SaveBans( BanListRecord bans )
	{
		this.bans = bans;
		return Task.CompletedTask;
	}

	public Task AppendLog( LogEntry entry ) => Task.CompletedTask;

	public Task<string?> LoadCustomDocument( string collection, string id )
	{
		if ( customDocuments.TryGetValue( collection, out var bucket ) && bucket.TryGetValue( id, out var json ) )
			return Task.FromResult<string?>( json );

		return Task.FromResult<string?>( null );
	}

	public Task SaveCustomDocument( string collection, string id, string json )
	{
		if ( !customDocuments.TryGetValue( collection, out var bucket ) )
		{
			bucket = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
			customDocuments[collection] = bucket;
		}

		bucket[id] = json;
		return Task.CompletedTask;
	}

	public Task<IReadOnlyList<(string Id, string Json)>> LoadAllCustomDocuments( string collection )
	{
		var list = new List<(string Id, string Json)>();
		if ( customDocuments.TryGetValue( collection, out var bucket ) )
		{
			foreach ( var (id, json) in bucket )
				list.Add( (id, json) );
		}

		return Task.FromResult<IReadOnlyList<(string, string)>>( list );
	}

	public Task<bool> DeleteCustomDocument( string collection, string id )
	{
		if ( customDocuments.TryGetValue( collection, out var bucket ) )
			return Task.FromResult( bucket.Remove( id ) );

		return Task.FromResult( false );
	}
}
