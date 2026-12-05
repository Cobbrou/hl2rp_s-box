#nullable enable

using System;

namespace Nexus.Interaction;

/// <summary>
/// Contextual interaction menu payload sent from host to caller by targeted RPC.
/// </summary>
public sealed class InteractionMenuSnapshot
{
	public Guid TargetId { get; set; }
	public string Title { get; set; } = "";
	public List<InteractionOption> Options { get; set; } = new();
}
