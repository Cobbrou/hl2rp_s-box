#nullable enable

using System;
using System.Text.Json;

namespace Nexus.Characters;

/// <summary>
/// Client-side list of the names this player's character knows, keyed by the connection of the player
/// playing each known character. Sent by the host (<see cref="RecognitionNet"/>); a missing entry means a stranger.
/// Added to the NexusServer object on every machine.
/// </summary>
[Title( "Recognition Client" ), Category( "Nexus" ), Icon( "visibility" )]
public sealed class RecognitionClient : Component
{
	public static RecognitionClient? Current => Game.ActiveScene?.Get<RecognitionClient>();

	Dictionary<Guid, string> names = new();

	/// <summary>
	/// Bumped on every update, for UI build hashes.
	/// </summary>
	public int Version { get; private set; }

	/// <summary>
	/// The name under which the character played by <paramref name="connectionId"/> is known, or null.
	/// </summary>
	public string? NameOf( Guid connectionId ) => names.TryGetValue( connectionId, out var name ) ? name : null;

	internal void Apply( string json )
	{
		try
		{
			names = JsonSerializer.Deserialize<Dictionary<Guid, string>>( json ) ?? new();
			Version++;
		}
		catch ( JsonException e )
		{
			Log.Warning( $"[Nexus] Bad known names from host: {e.Message}" );
		}
	}
}
