#nullable enable

using System;
using Nexus.Characters;

namespace Nexus.Player;

/// <summary>
/// The single host-side path for lethal damage (weapons, falls…): lowers health, tells the victim, logs
/// <c>combat.damage</c>, runs <see cref="ICombatHooks.OnCharacterDamaged"/> and hands a fatal hit to <see cref="DeathService"/>.
/// </summary>
public sealed class DamageService
{
	readonly NexusLogger logger;
	readonly Func<IEnumerable<ICombatHooks>> hooks;
	readonly Func<DeathService?> deaths;

	public DamageService( NexusLogger logger, Func<IEnumerable<ICombatHooks>> hooks, Func<DeathService?> deaths )
	{
		this.logger = logger;
		this.hooks = hooks;
		this.deaths = deaths;
	}

	/// <summary>
	/// Deal <paramref name="damage"/> to <paramref name="victim"/>'s character. <paramref name="cause"/> is a short code
	/// (<c>weapon:hl2.usp</c>, <c>fall</c>) kept in the logs and passed to the death cycle. Host only.
	/// </summary>
	public void Apply( PlayerContext victim, float damage, PlayerContext? attacker, string cause, Dictionary<string, object?>? payload = null )
	{
		var character = victim.Character;
		if ( character is null || damage <= 0f || character.Health <= 0f )
			return;

		character.Health = MathF.Max( 0f, character.Health - damage );
		CharacterNet.SendHealth( victim.Connection, character.Health );

		var data = payload is null ? new Dictionary<string, object?>() : new Dictionary<string, object?>( payload );
		data["cause"] = cause;
		data["damage"] = MathF.Round( damage, 1 );
		data["remainingHealth"] = MathF.Round( character.Health, 1 );

		var by = attacker?.Character is { } source ? $" by {source.Name}" : "";
		logger.Write( "combat.damage",
			$"{character.Name} took {damage:0} dmg ({cause}){by} (hp: {character.Health:0})",
			attacker?.Actor,
			target: victim.Actor,
			payload: data );

		foreach ( var hook in hooks() )
			hook.OnCharacterDamaged( attacker, victim, damage, character.Health );

		// Death raises OnCharacterDowned( "lethal" ) and OnCharacterDied for every hook.
		if ( character.Health <= 0f )
			deaths()?.Kill( victim, attacker, cause );
	}
}
