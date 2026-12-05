#nullable enable

using Nexus.Accounts;
using Nexus.Characters;

namespace Nexus;

/// <summary>
/// Everything a host-side entry point needs about the player who called it (docs/11-conventions.md §3).
/// Get one with <see cref="NexusServer.Resolve"/>. Host only, short-lived: don't store it.
/// </summary>
public sealed class PlayerContext
{
	public NexusServer Server { get; }
	public AccountSession Session { get; }

	public PlayerContext( NexusServer server, AccountSession session )
	{
		Server = server;
		Session = session;
	}

	public Connection Connection => Session.Connection;
	public AccountRecord Account => Session.Account;

	/// <summary>
	/// The character being played, or null while the player is in the character menu.
	/// </summary>
	public CharacterRecord? Character => Server.Characters?.GetActive( Connection );

	/// <summary>
	/// True once the player has picked a character.
	/// </summary>
	public bool HasCharacter => Character is not null;

	public string Role => Server.PermissionService?.GetRole( Session ) ?? RoleDefinition.User;

	public LogActor Actor
	{
		get
		{
			var actor = LogActor.FromConnection( Connection );
			actor.CharacterId = Character?.Id;
			return actor;
		}
	}

	public bool Has( string node ) => Server.PermissionService?.Has( Session, Character, node ) ?? false;

	/// <summary>
	/// See <see cref="RateLimiter.TryConsume"/>. False means: drop the request silently.
	/// </summary>
	public bool RateLimit( string action, int max, float perSeconds )
	{
		return Server.RateLimiter?.TryConsume( Connection.Id, action, max, perSeconds ) ?? false;
	}

	/// <summary>
	/// Show a localized message to this player only. <paramref name="key"/> is a localization token.
	/// </summary>
	public void Notify( string key, Dictionary<string, string>? args = null ) => Server.Notify( Connection, key, args );
}
