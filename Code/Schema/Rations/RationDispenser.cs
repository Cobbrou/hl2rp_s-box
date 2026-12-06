#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Interaction;

namespace Nexus.HL2.Rations;

/// <summary>
/// Combine ration dispenser placed in a map (docs/04-mecaniques.md §4.4).
/// Citizens insert their CID card (E interaction with a short progress bar) to receive a status-based ration.
/// </summary>
[Title( "Ration Dispenser" ), Category( "Nexus HL2" ), Icon( "local_dining" )]
public sealed class RationDispenser : Component, IInteractable
{
	public const string DispenseOptionId = "dispense";

	/// <summary>
	/// Stable identifier for logging and map setup (e.g. <c>plaza_dispenser_1</c>).
	/// </summary>
	[Property] public string DispenserId { get; set; } = "ration_dispenser";

	/// <summary>
	/// Localization token shown under the crosshair.
	/// </summary>
	[Property] public string DisplayName { get; set; } = "#hl2.ration.dispenser";

	/// <summary>
	/// Cooldown in real seconds between two rations (default: 7200 = 2 hours, docs/04-mecaniques.md §4.4).
	/// </summary>
	[Property] public float CooldownSeconds { get; set; } = 7200f;

	/// <summary>
	/// Maximum world-unit reach to use this dispenser.
	/// </summary>
	[Property] public float InteractRange { get; set; } = 120f;

	public string GetInteractionTitle()
	{
		var raw = string.IsNullOrEmpty( DisplayName ) ? "#hl2.ration.dispenser" : DisplayName;
		var translated = raw.StartsWith( '#' ) ? Language.GetPhrase( raw[1..] ) : raw;
		return string.IsNullOrEmpty( translated ) ? raw : translated;
	}

	public float GetInteractionRange() => InteractRange;

	public IEnumerable<InteractionOption> GetInteractionOptions( PlayerContext ctx )
	{
		yield return new InteractionOption
		{
			Id = DispenseOptionId,
			LabelKey = "hl2.ration.insert_cid",
			DurationSeconds = 1.5f,
			ProgressLabelKey = "hl2.ration.dispensing",
			Order = 10
		};
	}

	public async Task<string?> ExecuteInteraction( PlayerContext ctx, string optionId )
	{
		if ( !string.Equals( optionId, DispenseOptionId, StringComparison.OrdinalIgnoreCase ) )
			return null;

		var system = RationSystem.Current;
		if ( system is null )
			return "err.generic";

		var (_, messageKey, args) = await system.Rations.TryDispense( ctx, this );
		if ( messageKey is not null )
			ctx.Notify( messageKey, args );

		return null;
	}
}
