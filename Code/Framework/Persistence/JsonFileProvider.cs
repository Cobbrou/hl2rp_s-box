#nullable enable

using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Inventory;

namespace Nexus.Persistence;

/// <summary>
/// Stores one JSON file per document in a <see cref="BaseFileSystem"/> (normally <see cref="FileSystem.Data"/>).
/// Layout: <c>config.json</c>, <c>accounts/{steamId}.json</c>, <c>characters/{steamId}/{characterId}.json</c>,
/// <c>bans.json</c>, <c>logs/{yyyy-MM-dd}.jsonl</c>.
/// </summary>
public sealed class JsonFileProvider : IPersistenceProvider
{
	const string AccountsFolder = "accounts";
	const string CharactersFolder = "characters";
	const string InventoriesFolder = "inventories";
	const string WorldFolder = "world";
	const string LogsFolder = "logs";
	const string BansFile = "bans.json";
	const string ConfigFile = "config.json";
	const string BackupSuffix = ".bak";
	const string CorruptSuffix = ".corrupt";

	readonly BaseFileSystem fs;
	readonly DocumentMigrator migrator;
	readonly JsonSerializerOptions documentOptions;
	readonly JsonSerializerOptions logOptions;

	public bool IsDurable => true;

	public JsonFileProvider( BaseFileSystem fs, DocumentMigrator migrator )
	{
		this.fs = fs;
		this.migrator = migrator;

		documentOptions = CreateOptions( indented: true );
		logOptions = CreateOptions( indented: false );

		fs.CreateDirectory( AccountsFolder );
		fs.CreateDirectory( CharactersFolder );
		fs.CreateDirectory( InventoriesFolder );
		fs.CreateDirectory( WorldFolder );
		fs.CreateDirectory( LogsFolder );
	}

	static JsonSerializerOptions CreateOptions( bool indented )
	{
		var options = new JsonSerializerOptions
		{
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			DictionaryKeyPolicy = null,
			WriteIndented = indented,
			DefaultIgnoreCondition = JsonIgnoreCondition.Never
		};
		options.Converters.Add( new JsonStringEnumConverter( JsonNamingPolicy.CamelCase ) );
		return options;
	}

	public Task<ServerConfig?> LoadConfig()
	{
		return Task.FromResult( Read<ServerConfig>( "config", ConfigFile, ServerConfig.CurrentSchemaVersion ) );
	}

	public Task SaveConfig( ServerConfig config )
	{
		Write( ConfigFile, config );
		return Task.CompletedTask;
	}

	public Task<AccountRecord?> LoadAccount( ulong steamId )
	{
		return Task.FromResult( Read<AccountRecord>( "account", AccountPath( steamId ), AccountRecord.CurrentSchemaVersion ) );
	}

	public Task SaveAccount( AccountRecord account )
	{
		Write( AccountPath( account.SteamId ), account );
		return Task.CompletedTask;
	}

	public Task<CharacterLoadResult> LoadCharacters( ulong steamId )
	{
		var result = new CharacterLoadResult();
		ReadCharacterFolder( $"{CharactersFolder}/{steamId}", result );
		return Task.FromResult( result );
	}

	public Task<CharacterLoadResult> LoadAllCharacters()
	{
		var result = new CharacterLoadResult();
		foreach ( var folder in fs.FindDirectory( CharactersFolder, "*", false ) )
		{
			ReadCharacterFolder( $"{CharactersFolder}/{folder}", result );
		}
		return Task.FromResult( result );
	}

	public Task SaveCharacter( CharacterRecord character )
	{
		var folder = $"{CharactersFolder}/{character.OwnerSteamId}";
		fs.CreateDirectory( folder );
		Write( $"{folder}/{character.Id}.json", character );
		return Task.CompletedTask;
	}

	public Task<InventoryRecord?> LoadInventory( Guid inventoryId )
	{
		return Task.FromResult( Read<InventoryRecord>( "inventory", $"{InventoriesFolder}/{inventoryId}.json", InventoryRecord.CurrentSchemaVersion ) );
	}

	public Task SaveInventory( InventoryRecord inventory )
	{
		fs.CreateDirectory( InventoriesFolder );
		Write( $"{InventoriesFolder}/{inventory.Id}.json", inventory );
		return Task.CompletedTask;
	}

	public Task<WorldStateRecord?> LoadWorldState( string mapId )
	{
		return Task.FromResult( Read<WorldStateRecord>( "world_state", WorldStatePath( mapId ), WorldStateRecord.CurrentSchemaVersion ) );
	}

	public Task SaveWorldState( WorldStateRecord state )
	{
		fs.CreateDirectory( WorldFolder );
		Write( WorldStatePath( state.Map ), state );
		return Task.CompletedTask;
	}

	static string WorldStatePath( string mapId )
	{
		var safe = string.IsNullOrWhiteSpace( mapId ) ? "default" : mapId.Replace( '/', '_' ).Replace( '\\', '_' ).Replace( ':', '_' );
		return $"{WorldFolder}/{safe}.json";
	}

	void ReadCharacterFolder( string folder, CharacterLoadResult result )
	{
		if ( !fs.DirectoryExists( folder ) )
			return;

		foreach ( var file in fs.FindFile( folder, "*.json", false ) )
		{
			var path = $"{folder}/{file}";
			try
			{
				var character = Read<CharacterRecord>( "character", path, CharacterRecord.CurrentSchemaVersion );
				if ( character is not null )
					result.Characters.Add( character );
			}
			catch ( Exception e )
			{
				result.Errors.Add( $"{path}: {e.Message}" );
			}
		}
	}

	public Task<BanListRecord?> LoadBans()
	{
		return Task.FromResult( Read<BanListRecord>( "bans", BansFile, BanListRecord.CurrentSchemaVersion ) );
	}

	public Task SaveBans( BanListRecord bans )
	{
		Write( BansFile, bans );
		return Task.CompletedTask;
	}

	public Task AppendLog( LogEntry entry )
	{
		var path = $"{LogsFolder}/{entry.At:yyyy-MM-dd}.jsonl";
		var line = JsonSerializer.Serialize( entry, logOptions ) + "\n";
		var bytes = Encoding.UTF8.GetBytes( line );

		using var stream = fs.OpenWrite( path, FileMode.Append );
		stream.Write( bytes, 0, bytes.Length );
		return Task.CompletedTask;
	}

	public Task<string?> LoadCustomDocument( string collection, string id )
	{
		return Task.FromResult( ReadDocumentText( CustomDocumentPath( collection, id ) ) );
	}

	public Task SaveCustomDocument( string collection, string id, string json )
	{
		var folder = SanitizeSegment( collection );
		fs.CreateDirectory( folder );
		WriteDocumentText( CustomDocumentPath( collection, id ), json );
		return Task.CompletedTask;
	}

	public Task<IReadOnlyList<(string Id, string Json)>> LoadAllCustomDocuments( string collection )
	{
		var folder = SanitizeSegment( collection );
		var results = new List<(string Id, string Json)>();
		if ( !fs.DirectoryExists( folder ) )
			return Task.FromResult<IReadOnlyList<(string, string)>>( results );

		foreach ( var file in fs.FindFile( folder, "*.json", false ) )
		{
			var id = file.EndsWith( ".json", StringComparison.OrdinalIgnoreCase ) ? file[..^5] : file;
			var path = $"{folder}/{file}";
			try
			{
				var json = ReadDocumentText( path );
				if ( json is not null )
					results.Add( (id, json) );
			}
			catch ( Exception )
			{
				// Caller logs unreadable custom documents without crashing startup.
			}
		}

		return Task.FromResult<IReadOnlyList<(string, string)>>( results );
	}

	public Task<bool> DeleteCustomDocument( string collection, string id )
	{
		var path = CustomDocumentPath( collection, id );
		if ( !fs.FileExists( path ) )
			return Task.FromResult( false );

		DeleteDocument( path );
		return Task.FromResult( true );
	}

	static string CustomDocumentPath( string collection, string id )
	{
		return $"{SanitizeSegment( collection )}/{SanitizeSegment( id )}.json";
	}

	static string SanitizeSegment( string raw )
	{
		if ( string.IsNullOrWhiteSpace( raw ) )
			throw new ArgumentException( "Document segment cannot be empty." );

		var sb = new StringBuilder( raw.Length );
		foreach ( var c in raw )
		{
			if ( char.IsLetterOrDigit( c ) || c is '_' or '-' )
				sb.Append( c );
			else
				sb.Append( '_' );
		}

		var cleaned = sb.ToString();
		if ( cleaned.Length == 0 || cleaned == "." || cleaned == ".." )
			throw new ArgumentException( $"Invalid document segment: {raw}" );
		return cleaned;
	}

	static string AccountPath( ulong steamId ) => $"{AccountsFolder}/{steamId}.json";

	T? Read<T>( string kind, string path, int currentVersion ) where T : class
	{
		var text = ReadDocumentText( path );
		if ( text is null )
			return null;

		var document = JsonNode.Parse( text ) as JsonObject
			?? throw new InvalidDataException( $"{path} is not a JSON object" );

		document = migrator.Migrate( kind, document, currentVersion, out var originalVersion );

		var result = document.Deserialize<T>( documentOptions )
			?? throw new InvalidDataException( $"{path} deserialized to null" );

		if ( originalVersion != currentVersion )
		{
			// Keep the pre-migration file next to the new one, so a bad migration can be undone by hand.
			fs.WriteAllText( $"{path}.v{originalVersion}.bak", text );
			Write( path, result );
		}

		return result;
	}

	void Write<T>( string path, T document )
	{
		// Serialize before touching the disk: a serialization error leaves both files as they were.
		WriteDocumentText( path, JsonSerializer.Serialize( document, documentOptions ) );
	}

	/// <summary>
	/// <see cref="BaseFileSystem"/> has no atomic rename, so a crash during a write can truncate the file.
	/// The new text goes to <c>{path}.bak</c> first, then to <paramref name="path"/>: whenever the process dies,
	/// at least one of the two files holds a complete document (the old one or the new one).
	/// </summary>
	void WriteDocumentText( string path, string text )
	{
		fs.WriteAllText( path + BackupSuffix, text );
		fs.WriteAllText( path, text );
	}

	/// <summary>
	/// Text of a document, or null if it doesn't exist. When the main file is missing or is not a JSON object
	/// (truncated by a crash) and the backup is valid, the backup wins: the main file is restored from it and the
	/// damaged one is kept as <c>{path}.corrupt</c>. Otherwise the main text is returned as is, for the caller
	/// to report as unreadable.
	/// </summary>
	string? ReadDocumentText( string path )
	{
		var backupPath = path + BackupSuffix;
		var main = fs.FileExists( path ) ? fs.ReadAllText( path ) : null;
		if ( main is not null && IsJsonObject( main ) )
			return main;

		if ( !fs.FileExists( backupPath ) )
			return main;

		var backup = fs.ReadAllText( backupPath );
		if ( !IsJsonObject( backup ) )
			return main;

		if ( main is not null )
			fs.WriteAllText( path + CorruptSuffix, main );

		fs.WriteAllText( path, backup );
		Log.Warning( $"[Nexus] {path} was {(main is null ? "missing" : "damaged")}: restored from {backupPath}" );
		return backup;
	}

	static bool IsJsonObject( string text )
	{
		if ( string.IsNullOrWhiteSpace( text ) )
			return false;

		try
		{
			return JsonNode.Parse( text ) is JsonObject;
		}
		catch ( JsonException )
		{
			return false;
		}
	}

	void DeleteDocument( string path )
	{
		fs.DeleteFile( path );
		if ( fs.FileExists( path + BackupSuffix ) )
			fs.DeleteFile( path + BackupSuffix );
	}
}
