#nullable enable

namespace Nexus.Chat;

/// <summary>
/// Extension points of the chat (docs/05-architecture.md §6). Implement it on a <see cref="GameObjectSystem"/>
/// or a scene component; every implementation is called, on the host only. Every method has a default.
/// </summary>
public interface IChatHooks
{
	/// <summary>
	/// Called once at startup, after the framework's classes: register the schema's own (radio, dispatch…).
	/// </summary>
	void RegisterChatClasses( ChatRegistry registry ) { }

	/// <summary>
	/// Veto a message after the framework's checks passed (gagged, unconscious…). Return an error localization
	/// key to refuse, or null to allow. The first refusal wins.
	/// </summary>
	string? CanSendChat( ChatMessage message ) => null;
}
