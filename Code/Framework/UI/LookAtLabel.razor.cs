#nullable enable

using System;
using Nexus.Characters;
using Nexus.Interaction;
using Nexus.Player;

namespace Nexus.UI;

/// <summary>
/// Under the crosshair: the name of the player being looked at if this character knows them (otherwise an
/// excerpt of their physical description), or the label of a nearby <see cref="IInteractable"/> (ground item,
/// world container…) with a subtle <c>[E]</c> prompt (docs/07-ui-ux.md §1).
/// </summary>
[Title( "Look At Label" ), Category( "Nexus" ), Icon( "person_search" )]
public sealed partial class LookAtLabel
{
	public static LookAtLabel? Current => Game.ActiveScene?.Get<LookAtLabel>();

	/// <summary>
	/// How far, in world units, a player can be read (about 6 m).
	/// </summary>
	public const float Range = 250f;

	const float InteractHintRange = 140f;
	const int ExcerptLength = 64;
	const float RefreshSeconds = 0.1f;

	TimeSince sinceRefresh;

	public bool HasTarget { get; private set; }
	bool IsKnown { get; set; }
	public bool CanInteract { get; private set; }
	public bool IsLookingAtInteractable => HasTarget && CanInteract;
	string Text { get; set; } = "";

	protected override void OnUpdate()
	{
		if ( sinceRefresh < RefreshSeconds )
			return;

		sinceRefresh = 0;
		Refresh();
	}

	void Refresh()
	{
		HasTarget = false;
		CanInteract = false;

		if ( CharacterClient.Current is not { InMenu: false } || InventoryPanel.IsAnyOpen || InteractionMenu.IsAnyOpen || VendorPanel.IsAnyOpen )
			return;

		var local = Connection.Local;
		var mine = Scene.GetAll<NexusPawn>().FirstOrDefault( p => p.Network.OwnerId == local.Id );
		if ( mine is null || mine.IsObserver )
			return;

		// Check direct raycast onto a non-pawn interactable (world item, locker…) first.
		var interactableObj = InteractionTargetFinder.Find( Scene, mine, InteractHintRange );
		if ( interactableObj is not null && interactableObj.GetComponent<NexusPawn>() is null )
		{
			var interactable = interactableObj.Components.Get<IInteractable>();
			if ( interactable is not null )
			{
				Text = interactable.GetInteractionTitle();
				IsKnown = true;
				CanInteract = true;
				HasTarget = Text.Length > 0;
				return;
			}
		}

		var target = PawnLook.Find( Scene, mine, Range );
		if ( target is null )
			return;

		var name = RecognitionClient.Current?.NameOf( target.Network.OwnerId );
		IsKnown = name is not null;
		Text = name ?? CharacterValidator.Excerpt( target.CharacterDescription, ExcerptLength );
		CanInteract = Vector3.DistanceBetween( mine.EyePosition, target.WorldPosition ) <= InteractHintRange + 24f;
		HasTarget = Text.Length > 0;
	}

	protected override int BuildHash() => HashCode.Combine( HasTarget, IsKnown, CanInteract, Text );
}
