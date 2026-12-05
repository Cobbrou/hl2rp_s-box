#nullable enable

namespace Nexus.Interaction;

/// <summary>
/// Timed progress bar payload sent from host to the acting player by targeted RPC.
/// </summary>
public sealed class ProgressBarState
{
	public bool Active { get; set; }
	public string LabelKey { get; set; } = "";
	public float DurationSeconds { get; set; }
}
