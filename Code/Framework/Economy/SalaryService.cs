#nullable enable

using System;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Factions;
using Nexus.Player;

namespace Nexus.Economy;

/// <summary>
/// Host-only service paying periodic faction salaries to active characters (docs/04-mecaniques.md §5.2).
/// Progress accrues only while a character is actively spawned in the world (not at the character menu
/// and not in staff observer mode).
/// </summary>
public sealed class SalaryService
{
	readonly AccountService accounts;
	readonly CharacterService characters;
	readonly FactionRegistry factions;
	readonly PawnService pawns;
	readonly WalletService wallet;
	readonly Action<Connection, string, Dictionary<string, string>?> notify;

	readonly Dictionary<Guid, float> elapsedByCharacter = new();

	public SalaryService(
		AccountService accounts,
		CharacterService characters,
		FactionRegistry factions,
		PawnService pawns,
		WalletService wallet,
		Action<Connection, string, Dictionary<string, string>?> notify )
	{
		this.accounts = accounts;
		this.characters = characters;
		this.factions = factions;
		this.pawns = pawns;
		this.wallet = wallet;
		this.notify = notify;
	}

	/// <summary>
	/// Advance active play timers by <paramref name="deltaSeconds"/> and pay due salaries.
	/// </summary>
	public void Tick( float deltaSeconds )
	{
		if ( deltaSeconds <= 0f )
			return;

		foreach ( var (connId, character) in characters.Active.ToList() )
		{
			var session = accounts.Sessions.FirstOrDefault( s => s.Connection.Id == connId );
			if ( session is null || !session.Connection.IsActive )
				continue;

			var pawn = pawns.Get( session.Connection );
			if ( pawn is null || !pawn.IsValid() || pawn.IsObserver )
				continue;

			var faction = factions.Get( character.Faction );
			if ( faction is null )
				continue;

			var (amount, intervalMinutes) = faction.GetSalary( character.Rank );
			if ( amount <= 0 || intervalMinutes <= 0 )
				continue;

			var intervalSeconds = intervalMinutes * 60f;
			var elapsed = elapsedByCharacter.GetValueOrDefault( character.Id ) + deltaSeconds;

			if ( elapsed < intervalSeconds )
			{
				elapsedByCharacter[character.Id] = elapsed;
				continue;
			}

			elapsedByCharacter[character.Id] = elapsed - intervalSeconds;
			var result = wallet.TryAdd( character, amount, "salary", actor: null, logType: "money.salary",
				payload: new Dictionary<string, object?>
				{
					["faction"] = character.Faction,
					["rank"] = character.Rank,
					["intervalMinutes"] = intervalMinutes
				} );

			if ( result.Ok )
			{
				notify( session.Connection, "ui.economy.salary_paid", new Dictionary<string, string>
				{
					["Amount"] = amount.ToString(),
					["Faction"] = faction.DisplayName
				} );
			}
		}
	}

	public void Forget( Guid characterId )
	{
		elapsedByCharacter.Remove( characterId );
	}
}
