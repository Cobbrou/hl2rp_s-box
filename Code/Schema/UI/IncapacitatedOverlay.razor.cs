#nullable enable

using System;
using Nexus.Characters;
using Nexus.Player;

namespace Nexus.HL2.UI;

/// <summary>
/// Full-screen blackout when knocked unconscious and subtle top status banner while handcuffed / escorted.
/// </summary>
[Title( "Incapacitated Overlay" ), Category( "Nexus HL2" ), Icon( "lock" )]
public sealed partial class IncapacitatedOverlay
{
	bool IsRestrained { get; set; }
	bool IsUnconscious { get; set; }
	bool IsEscorted { get; set; }

	protected override void OnUpdate()
	{
		if ( CharacterClient.Current is not { InMenu: false } )
		{
			IsRestrained = false;
			IsUnconscious = false;
			IsEscorted = false;
			return;
		}

		var local = Connection.Local;
		var pawn = local is null
			? null
			: Scene.GetAll<NexusPawn>().FirstOrDefault( p => p.Network.OwnerId == local.Id );

		IsRestrained = pawn is not null && pawn.IsRestrained;
		IsUnconscious = pawn is not null && pawn.IsUnconscious;
		IsEscorted = pawn is not null && pawn.EscortedBy != Guid.Empty;
	}

	protected override int BuildHash() => HashCode.Combine( IsRestrained, IsUnconscious, IsEscorted );
}
