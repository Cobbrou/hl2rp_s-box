#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Persistence;

namespace Nexus;

/// <summary>
/// Structured logger: prints to the console and appends to the persistence provider (JSONL on disk).
/// Every economic, item transfer and admin action must go through here.
/// </summary>
public sealed class NexusLogger
{
	readonly IPersistenceProvider persistence;

	public NexusLogger( IPersistenceProvider persistence )
	{
		this.persistence = persistence;
	}

	public void Write( string type, string message, LogActor? actor = null, LogActor? target = null, Dictionary<string, object?>? payload = null )
	{
		var entry = new LogEntry
		{
			At = DateTime.UtcNow,
			Type = type,
			Message = message,
			Actor = actor,
			Target = target,
			Payload = payload
		};

		Log.Info( $"[{type}] {message}" );
		_ = Append( entry );
	}

	async Task Append( LogEntry entry )
	{
		try
		{
			await persistence.AppendLog( entry );
		}
		catch ( Exception e )
		{
			Log.Warning( $"[nexus.log] Could not persist log entry {entry.Type}: {e.Message}" );
		}
	}
}
