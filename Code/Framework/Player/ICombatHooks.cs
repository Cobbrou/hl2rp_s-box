#nullable enable

using Nexus.Items;

namespace Nexus.Player;

/// <summary>
/// Extension point for weapon hits, damage and incapacitation (ADR 0003).
/// Lets the schema implement non-lethal weapons (stunstick) and biosignal loss without touching framework code.
/// </summary>
public interface ICombatHooks
{
	/// <summary>
	/// Called when a player attacks with an equipped raised weapon and hits <paramref name="victimPawn"/>.
	/// Return <c>true</c> to replace the framework's default lethal damage (e.g. non-lethal stun).
	/// </summary>
	bool OnWeaponAttack( PlayerContext attacker, NexusPawn victimPawn, PlayerContext victim, ItemDefinition weapon, ItemInstance instance ) => false;

	/// <summary>
	/// Called after a character takes lethal damage.
	/// </summary>
	void OnCharacterDamaged( PlayerContext? attacker, PlayerContext victim, float damage, float remainingHealth ) { }

	/// <summary>
	/// Called when a character reaches 0 health or falls unconscious.
	/// </summary>
	void OnCharacterDowned( PlayerContext? attacker, PlayerContext victim, string reason ) { }
}
