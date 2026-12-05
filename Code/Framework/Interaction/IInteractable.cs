#nullable enable

using System.Threading.Tasks;

namespace Nexus.Interaction;

/// <summary>
/// Implemented by scene components players can look at and interact with using the Use key (E)
/// (docs/07-ui-ux.md §1, "Menu d'interaction").
/// </summary>
public interface IInteractable
{
	/// <summary>
	/// Localized title shown under the crosshair and at the top of the interaction menu.
	/// </summary>
	string GetInteractionTitle();

	/// <summary>
	/// Maximum world-unit distance from which a player can interact (0 = server default).
	/// </summary>
	float GetInteractionRange() => 0f;

	/// <summary>
	/// Actions available to <paramref name="ctx"/> right now. Called on the host.
	/// </summary>
	IEnumerable<InteractionOption> GetInteractionOptions( PlayerContext ctx );

	/// <summary>
	/// Execute <paramref name="optionId"/> on the host. Return an optional notification/error key, or null.
	/// </summary>
	Task<string?> ExecuteInteraction( PlayerContext ctx, string optionId );
}
