#nullable enable

using System;
using Nexus.Characters;
using Nexus.Inventory;
using Nexus.Items.Behaviors;
using Nexus.Player;

namespace Nexus.UI;

/// <summary>
/// Minimalist bottom-right indicator showing the equipped weapon, ammo count and whether it is raised or lowered
/// (docs/07-ui-ux.md §1). Hidden when unarmed or in the character menu.
/// </summary>
[Title( "Weapon Status HUD" ), Category( "Nexus" ), Icon( "security" )]
public sealed partial class WeaponStatusHud
{
	bool Visible { get; set; }
	string WeaponName { get; set; } = "";
	string AmmoText { get; set; } = "";
	bool IsRaised { get; set; }

	protected override void OnUpdate()
	{
		if ( CharacterClient.Current is not { InMenu: false } )
		{
			Visible = false;
			return;
		}

		var pawn = FindLocalPawn();
		if ( pawn is null || pawn.IsObserver || string.IsNullOrEmpty( pawn.EquippedWeaponId ) )
		{
			Visible = false;
			return;
		}

		var def = NexusServer.Current?.Items?.Get( pawn.EquippedWeaponId );
		var rawName = def?.DisplayName ?? pawn.EquippedWeaponId;
		WeaponName = rawName.StartsWith( '#' ) ? Language.GetPhrase( rawName[1..] ) : rawName;
		IsRaised = pawn.IsWeaponRaised;

		AmmoText = "";
		var clipSize = def?.GetIntParam( "clipSize" ) ?? 0;
		if ( clipSize > 0 )
		{
			var primary = InventoryClient.Current?.Primary;
			var equipped = primary?.Items.FirstOrDefault( i => i.GetBool( WeaponBehavior.EquippedKey ) );
			if ( equipped is not null )
				AmmoText = $"{equipped.GetInt( WeaponBehavior.AmmoKey )} / {clipSize}";
		}

		Visible = true;
	}

	NexusPawn? FindLocalPawn()
	{
		foreach ( var pawn in Scene.GetAll<NexusPawn>() )
		{
			if ( pawn.IsValid() && !pawn.IsProxy )
				return pawn;
		}

		return null;
	}

	protected override int BuildHash() => HashCode.Combine( Visible, WeaponName, AmmoText, IsRaised );
}
