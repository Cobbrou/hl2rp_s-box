#nullable enable

namespace Nexus.Interaction;

/// <summary>
/// One contextual action offered when looking at an <see cref="IInteractable"/> and pressing E.
/// </summary>
public sealed class InteractionOption
{
	public string Id { get; set; } = "";
	public string LabelKey { get; set; } = "";

	/// <summary>
	/// Seconds the player must hold position before the action finishes (0 = instant).
	/// </summary>
	public float DurationSeconds { get; set; }

	/// <summary>
	/// Optional localization key shown on the progress bar while <see cref="DurationSeconds"/> ticks.
	/// Defaults to <see cref="LabelKey"/> when empty.
	/// </summary>
	public string ProgressLabelKey { get; set; } = "";

	public int Order { get; set; }
}
