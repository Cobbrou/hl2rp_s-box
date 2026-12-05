namespace Nexus;

/// <summary>
/// How the current host is running. Decides whether progress is persisted (ADR 0002).
/// </summary>
public enum ServerMode
{
	/// <summary>
	/// Not started yet, or this machine is a client.
	/// </summary>
	None,

	/// <summary>
	/// Dedicated server: the only production mode, data is persisted.
	/// </summary>
	Dedicated,

	/// <summary>
	/// Play session in the editor, persisted locally for development.
	/// </summary>
	Editor,

	/// <summary>
	/// Player-hosted lobby: data lives in memory and is lost when the session ends.
	/// </summary>
	Demo
}
