#nullable enable

using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Nexus.Accounts;

namespace Nexus.Persistence;

/// <summary>
/// Stores one JSON file per document in a <see cref="BaseFileSystem"/> (normally <see cref="FileSystem.Data"/>).
/// Layout: <c>config.json</c>, <c>accounts/{steamId}.json</c>, <c>bans.json</c>, <c>logs/{yyyy-MM-dd}.jsonl</c>.
/// </summary>
public sealed class JsonFileProvider : IPersistenceProvider
{
	const string AccountsFolder = "accounts";
	const string LogsFolder = "logs";
	const string BansFile = "bans.json";
	const string ConfigFile = "config.json";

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

	static string AccountPath( ulong steamId ) => $"{AccountsFolder}/{steamId}.json";

	T? Read<T>( string kind, string path, int currentVersion ) where T : class
	{
		if ( !fs.FileExists( path ) )
			return null;

		var text = fs.ReadAllText( path );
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
		// 🔍 BaseFileSystem has no atomic rename: a crash during this call can truncate the file.
		fs.WriteAllText( path, JsonSerializer.Serialize( document, documentOptions ) );
	}
}
