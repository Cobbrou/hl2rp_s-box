#nullable enable

namespace Nexus.Commands;

/// <summary>
/// Extension point allowing the schema to register its own chat/console commands into the framework's
/// <see cref="CommandRegistry"/> without modifying <c>Code/Framework/</c> (ADR 0003).
/// Implement on a <see cref="GameObjectSystem"/> or scene component; called once on the host at boot.
/// </summary>
public interface ICommandHooks
{
	void RegisterCommands( CommandRegistry registry ) { }
}
