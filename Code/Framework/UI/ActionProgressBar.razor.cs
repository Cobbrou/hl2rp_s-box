#nullable enable

using System;
using Nexus.Characters;
using Nexus.Interaction;

namespace Nexus.UI;

/// <summary>
/// Cancelable progress bar for timed actions driven by <see cref="InteractionService"/> (docs/07-ui-ux.md §1).
/// </summary>
[Title( "Action Progress Bar" ), Category( "Nexus" ), Icon( "hourglass_top" )]
public sealed partial class ActionProgressBar
{
	bool IsShown { get; set; }
	string Label { get; set; } = "";
	int Percent { get; set; }

	protected override void OnUpdate()
	{
		var client = InteractionClient.Current;
		if ( CharacterClient.Current is not { InMenu: false } || client?.Progress is not { Active: true } state )
		{
			IsShown = false;
			return;
		}

		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			InteractionNet.RequestCancel();
			return;
		}

		IsShown = true;
		var clean = state.LabelKey.StartsWith( '#' ) ? state.LabelKey[1..] : state.LabelKey;
		var translated = Language.GetPhrase( clean );
		Label = string.IsNullOrEmpty( translated ) ? state.LabelKey : translated;

		var duration = MathF.Max( 0.05f, state.DurationSeconds );
		var elapsed = MathF.Max( 0f, RealTime.Now - client.ProgressStartedAt );
		Percent = (int)Math.Clamp( elapsed / duration * 100f, 0f, 100f );
	}

	protected override int BuildHash() => HashCode.Combine( IsShown, Label, Percent );
}
