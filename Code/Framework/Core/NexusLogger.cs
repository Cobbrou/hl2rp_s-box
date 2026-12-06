#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Persistence;

namespace Nexus;

/// <summary>
/// Structured logger: prints to the console and appends to the persistence provider (JSONL on disk).
/// Every economic, item transfer and admin action must go through here.
/// Also keeps the most recent entries in memory so staff can search them in game (<c>/logs</c>).
/// </summary>
public sealed class NexusLogger
{
	/// <summary>
	/// Entries kept in memory for in-game search. Older ones are only in the persisted logs.
	/// </summary>
	public const int RecentCapacity = 4000;

	readonly IPersistenceProvider persistence;
	readonly Queue<LogEntry> recent = new();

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

		recent.Enqueue( entry );
		while ( recent.Count > RecentCapacity )
			recent.Dequeue();

		Log.Info( $"[{type}] {message}" );
		_ = Append( entry );
	}

	/// <summary>
	/// Newest first, at most <paramref name="limit"/> entries since the server started. The filter is a list of
	/// words that must all match (type, message, names or SteamIDs, ignoring case); <c>type:admin.</c> keeps
	/// types starting with <c>admin.</c>. An empty filter matches everything.
	/// </summary>
	public List<LogEntry> Search( string? filter, int limit )
	{
		var words = (filter ?? "").Split( ' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
		var typePrefixes = words.Where( w => w.StartsWith( "type:", StringComparison.OrdinalIgnoreCase ) ).Select( w => w[5..] ).Where( w => w.Length > 0 ).ToList();
		var terms = words.Where( w => !w.StartsWith( "type:", StringComparison.OrdinalIgnoreCase ) ).ToList();

		return recent.Reverse()
			.Where( e => typePrefixes.All( p => e.Type.StartsWith( p, StringComparison.OrdinalIgnoreCase ) ) )
			.Where( e => terms.All( t => Matches( e, t ) ) )
			.Take( Math.Max( 0, limit ) )
			.ToList();
	}

	static bool Matches( LogEntry entry, string term )
	{
		return Contains( entry.Type, term ) || Contains( entry.Message, term ) || Matches( entry.Actor, term ) || Matches( entry.Target, term );
	}

	static bool Matches( LogActor? actor, string term )
	{
		return actor is not null && (Contains( actor.Name, term ) || Contains( actor.SteamId?.ToString(), term ) || Contains( actor.CharacterId?.ToString(), term ));
	}

	static bool Contains( string? text, string term ) => text is not null && text.Contains( term, StringComparison.OrdinalIgnoreCase );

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
