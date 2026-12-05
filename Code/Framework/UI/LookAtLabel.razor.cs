#nullable enable

using System;
using Nexus.Characters;
using Nexus.Player;

namespace Nexus.UI;

/// <summary>
/// Under the crosshair: the name of the player being looked at if this character knows them, otherwise an
/// excerpt of their physical description (docs/07-ui-ux.md, "regarder quelqu'un"). Names come only from
/// <see cref="RecognitionClient"/>: an unknown name is simply not on this machine.
/// </summary>
[Title( "Look At Label" ), Category( "Nexus" ), Icon( "person_search" )]
public sealed partial class LookAtLabel
{
	/// <summary>
	/// How far, in world units, a player can be read (about 6 m).
	/// </summary>
	public const float Range = 250f;

	const int ExcerptLength = 64;
	const float RefreshSeconds = 0.1f;

	TimeSince sinceRefresh;

	bool HasTarget { get; set; }
	bool IsKnown { get; set; }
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

		if ( CharacterClient.Current is not { InMenu: false } )
			return;

		var local = Connection.Local;
		var mine = Scene.GetAll<NexusPawn>().FirstOrDefault( p => p.Network.OwnerId == local.Id );
		if ( mine is null || mine.IsObserver )
			return;

		var target = PawnLook.Find( Scene, mine, Range );
		if ( target is null )
			return;

		var name = RecognitionClient.Current?.NameOf( target.Network.OwnerId );
		IsKnown = name is not null;
		Text = name ?? CharacterValidator.Excerpt( target.CharacterDescription, ExcerptLength );
		HasTarget = Text.Length > 0;
	}

	protected override int BuildHash() => HashCode.Combine( HasTarget, IsKnown, Text );
}
