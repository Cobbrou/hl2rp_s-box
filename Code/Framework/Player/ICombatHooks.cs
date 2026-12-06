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
	/// Called after a character takes lethal (non-stun) damage, before death is applied.
	/// </summary>
	void OnCharacterDamaged( PlayerContext? attacker, PlayerContext victim, float damage, float remainingHealth ) { }

	/// <summary>
	/// Called when a character reaches 0 health or falls unconscious.
	/// </summary>
	void OnCharacterDowned( PlayerContext? attacker, PlayerContext victim, string reason ) { }

	/// <summary>
	/// Called once when a character dies, after the pawn is marked dead and items were dropped.
	/// <paramref name="cause"/> is a short code: <c>weapon:&lt;itemId&gt;</c>, <c>admin</c>, …
	/// </summary>
	void OnCharacterDied( PlayerContext? attacker, PlayerContext victim, string cause ) { }

	/// <summary>
	/// Called when a dead character comes back: respawned at a spawn point, or revived in place by staff.
	/// </summary>
	void OnCharacterRespawned( PlayerContext victim, bool revivedInPlace ) { }

	/// <summary>
	/// Override the death drop rules for one item: <c>true</c> drops it, <c>false</c> keeps it, <c>null</c> lets
	/// <see cref="DeathSettings"/> decide. The first non-null answer wins.
	/// </summary>
	bool? ShouldDropOnDeath( PlayerContext victim, ItemDefinition definition, ItemInstance instance ) => null;
}
