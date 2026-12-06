#nullable enable

using System;
using System.Text.Json;

namespace Nexus.Characters;

/// <summary>
/// Client-side copy of this player's character menu, as last sent by the host. Read by the UI; never
/// changed by it: the UI sends requests through <see cref="CharacterNet"/> and waits for the next state.
/// Added to the NexusServer object on every machine.
/// </summary>
[Title( "Character Client" ), Category( "Nexus" ), Icon( "badge" )]
public sealed class CharacterClient : Component
{
	public static CharacterClient? Current => Game.ActiveScene?.Get<CharacterClient>();

	/// <summary>
	/// Null until the host sent the first state.
	/// </summary>
	public CharacterMenuState? State { get; private set; }

	/// <summary>
	/// Bumped on every update, for UI build hashes.
	/// </summary>
	public int Version { get; private set; }

	/// <summary>
	/// Active character's private health (0-100), pushed only to the owning client by targeted RPC.
	/// </summary>
	public float Health { get; private set; } = 100f;

	/// <summary>
	/// Bumped whenever <see cref="Health"/> changes.
	/// </summary>
	public int HealthVersion { get; private set; }

	/// <summary>
	/// True while the player has no character in play: the menu should be shown.
	/// </summary>
	public bool InMenu => State is null || State.ActiveCharacterId is null;

	internal void Apply( string json )
	{
		try
		{
			State = JsonSerializer.Deserialize<CharacterMenuState>( json );
			Version++;
		}
		catch ( JsonException e )
		{
			Log.Warning( $"[Nexus] Bad character state from host: {e.Message}" );
		}
	}

	internal void ApplyHealth( float health )
	{
		Health = Math.Clamp( health, 0f, 100f );
		HealthVersion++;
	}
}
