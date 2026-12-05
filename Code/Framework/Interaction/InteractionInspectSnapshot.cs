#nullable enable

namespace Nexus.Interaction;

/// <summary>
/// Text inspection overlay payload (e.g. reading a character's full physical description or examining an item).
/// </summary>
public sealed class InteractionInspectSnapshot
{
	public string Title { get; set; } = "";
	public string Body { get; set; } = "";
}
