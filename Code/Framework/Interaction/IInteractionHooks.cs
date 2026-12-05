#nullable enable

using System.Threading.Tasks;

namespace Nexus.Interaction;

/// <summary>
/// Extension points allowing the schema to add contextual actions to framework targets (e.g. handcuff or search
/// a <see cref="Player.NexusPawn"/> in M5) without modifying <c>Code/Framework/</c> (ADR 0003).
/// </summary>
public interface IInteractionHooks
{
	void CollectInteractionOptions( PlayerContext ctx, GameObject target, List<InteractionOption> options ) { }

	/// <summary>
	/// Return <c>(true, optionalMessageKey)</c> if this hook handled <paramref name="optionId"/>, else <c>(false, null)</c>.
	/// </summary>
	Task<(bool Handled, string? MessageKey)> TryExecuteInteraction( PlayerContext ctx, GameObject target, string optionId )
	{
		return Task.FromResult<(bool, string?)>( (false, null) );
	}
}
