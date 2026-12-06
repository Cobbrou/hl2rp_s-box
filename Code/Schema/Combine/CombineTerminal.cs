#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.HL2.Identity;
using Nexus.Interaction;

namespace Nexus.HL2.Combine;

/// <summary>
/// World-placed Combine Terminal (docs/04-mecaniques.md §4.6, docs/07-ui-ux.md §1).
/// Grants authorized Combine personnel access to citizen Datafiles, BOL notices, urban alert controls
/// and the active unit roster. Citizens are denied access.
/// </summary>
[Title( "Combine Terminal" ), Category( "Nexus HL2" ), Icon( "computer" )]
public sealed class CombineTerminal : Component, IInteractable
{
	public const string AccessOptionId = "access";

	[Property] public string TerminalId { get; set; } = "combine_terminal_1";
	[Property] public string DisplayName { get; set; } = "#hl2.terminal.combine";
	[Property] public float InteractRange { get; set; } = 135f;

	protected override void OnStart()
	{
		if ( GetComponent<Collider>() is null )
		{
			var collider = GameObject.AddComponent<BoxCollider>();
			collider.Scale = new Vector3( 40f, 40f, 64f );
		}
	}

	public string GetInteractionTitle()
	{
		if ( string.IsNullOrEmpty( DisplayName ) )
			return Language.GetPhrase( "hl2.terminal.combine" );

		var translated = DisplayName.StartsWith( '#' ) ? Language.GetPhrase( DisplayName[1..] ) : DisplayName;
		return string.IsNullOrEmpty( translated ) ? DisplayName : translated;
	}

	public float GetInteractionRange() => InteractRange;

	public IEnumerable<InteractionOption> GetInteractionOptions( PlayerContext ctx )
	{
		yield return new InteractionOption
		{
			Id = AccessOptionId,
			LabelKey = "hl2.terminal.access",
			Order = 10
		};
	}

	public Task<string?> ExecuteInteraction( PlayerContext ctx, string optionId )
	{
		if ( !string.Equals( optionId, AccessOptionId, StringComparison.OrdinalIgnoreCase ) )
			return Task.FromResult<string?>( null );

		if ( !ctx.Has( "hl2.cp.terminal" ) && !DatafileService.CanView( ctx ) )
			return Task.FromResult<string?>( "err.hl2.terminal.denied" );

		if ( CombineTerminalSystem.Current is null )
			return Task.FromResult<string?>( "err.generic" );

		CombineTerminalSystem.Current.OpenFor( ctx, this );
		return Task.FromResult<string?>( null );
	}
}
