#nullable enable

using System;
using System.Text.Json.Nodes;

namespace Nexus.Persistence;

/// <summary>
/// Upgrades persisted JSON documents to the version the code expects, one step at a time.
/// Each document kind ("account", "bans"…) has its own chain of steps, registered at startup.
/// </summary>
public sealed class DocumentMigrator
{
	public const string VersionField = "schemaVersion";

	readonly Dictionary<(string Kind, int FromVersion), Func<JsonObject, JsonObject>> steps = new();

	/// <summary>
	/// Register the step that turns a <paramref name="kind"/> document from <paramref name="fromVersion"/>
	/// into <paramref name="fromVersion"/> + 1. The step doesn't need to update the version field.
	/// </summary>
	public void Register( string kind, int fromVersion, Func<JsonObject, JsonObject> step )
	{
		steps[(kind, fromVersion)] = step;
	}

	/// <summary>
	/// Bring <paramref name="document"/> up to <paramref name="currentVersion"/>.
	/// Throws if the document has no version, is newer than the code, or a step is missing:
	/// in all those cases the caller must not overwrite the file.
	/// </summary>
	public JsonObject Migrate( string kind, JsonObject document, int currentVersion, out int originalVersion )
	{
		var versionNode = document[VersionField] ?? throw new InvalidOperationException( $"{kind} document has no {VersionField}" );
		var version = versionNode.GetValue<int>();
		originalVersion = version;

		if ( version > currentVersion )
		{
			throw new InvalidOperationException( $"{kind} document is version {version}, newer than this build ({currentVersion})" );
		}

		while ( version < currentVersion )
		{
			if ( !steps.TryGetValue( (kind, version), out var step ) )
			{
				throw new InvalidOperationException( $"No migration registered for {kind} v{version} -> v{version + 1}" );
			}

			document = step( document );
			version++;
			document[VersionField] = version;
		}

		return document;
	}
}
