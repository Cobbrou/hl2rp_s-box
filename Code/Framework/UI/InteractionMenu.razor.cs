#nullable enable

using System;
using Nexus.Characters;
using Nexus.Interaction;
using Nexus.Player;
using Sandbox.UI;

namespace Nexus.UI;

/// <summary>
/// Handles the Use key (E) for contextual interactions and displays either the action menu or the
/// full-text inspection card (docs/07-ui-ux.md §1, "Menu d'interaction" and full character description).
/// </summary>
[Title( "Interaction Menu" ), Category( "Nexus" ), Icon( "list_alt" )]
public sealed partial class InteractionMenu
{
	const float ClientHintRange = 160f;

	InteractionClient? Client => InteractionClient.Current;
	InteractionMenuSnapshot? Menu => Client?.Menu;
	InteractionInspectSnapshot? Inspect => Client?.Inspect;

	bool Visible => CharacterClient.Current is { InMenu: false };
	bool HasOverlay => Visible && (Menu is not null || Inspect is not null);

	public static bool IsAnyOpen => Game.ActiveScene?.Get<InteractionMenu>()?.HasOverlay ?? false;

	protected override void OnUpdate()
	{
		if ( !Visible )
		{
			Client?.ClearAll();
			return;
		}

		if ( HasOverlay )
		{
			if ( Input.EscapePressed )
			{
				Input.EscapePressed = false;
				Dismiss();
				return;
			}

			if ( Menu is not null )
			{
				for ( var i = 0; i < Math.Min( 9, Menu.Options.Count ); i++ )
				{
					if ( Input.Pressed( $"Slot{i + 1}" ) )
					{
						PickOption( Menu.Options[i].Id );
						return;
					}
				}
			}

			return;
		}

		// Don't trigger E while typing in chat, browsing inventory, or running a timed action.
		if ( Chatbox.IsAnyOpen || InventoryPanel.IsAnyOpen || VendorPanel.IsAnyOpen || Client?.Progress is { Active: true } )
			return;

		if ( Input.Pressed( "Use" ) )
		{
			var local = Connection.Local;
			var mine = Scene.GetAll<NexusPawn>().FirstOrDefault( p => p.Network.OwnerId == local.Id );
			if ( mine is null || mine.IsObserver )
				return;

			var hint = InteractionTargetFinder.Find( Scene, mine, ClientHintRange );
			if ( hint is not null )
				InteractionNet.RequestInteract( hint );
		}
	}

	void PickOption( string optionId )
	{
		if ( Menu is null )
			return;

		var targetId = Menu.TargetId.ToString();
		Client?.DismissMenu();
		InteractionNet.RequestSelectOption( targetId, optionId );
	}

	void Dismiss()
	{
		Client?.DismissMenu();
		Client?.DismissInspect();
	}

	void StopPropagation( PanelEvent e ) => e.StopPropagation();

	static string TranslateToken( string token )
	{
		if ( string.IsNullOrEmpty( token ) )
			return "";

		var clean = token.StartsWith( '#' ) ? token[1..] : token;
		if ( token.StartsWith( '#' ) || clean.Contains( '.' ) )
		{
			var translated = Language.GetPhrase( clean );
			if ( !string.IsNullOrEmpty( translated ) )
				return translated;
		}

		return token;
	}

	protected override int BuildHash() => HashCode.Combine( Visible, HasOverlay, Client?.Version ?? -1 );
}
