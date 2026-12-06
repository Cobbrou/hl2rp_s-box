#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Characters;
using Nexus.Economy;
using Nexus.HL2.Identity;

namespace Nexus.HL2.Combine;

/// <summary>
/// On-the-spot fines issued by Civil Protection (docs/04-mecaniques.md §5): tokens are taken from the citizen's
/// wallet and destroyed (a token sink), and the fine is written in their datafile as an infraction signed by the
/// unit. Host only; the caller resolves the target on the host.
/// </summary>
public sealed class FineService
{
	public const string Permission = "hl2.cp.fine";
	public const int ReasonMinLength = 3;
	public const int ReasonMaxLength = 200;

	/// <summary>
	/// Error key with its arguments, or null when the fine can be issued. Pure: no state is touched.
	/// </summary>
	public static (string Key, Dictionary<string, string>? Args)? Check( int amount, string reason, int maxFine, bool isSelf, bool targetHasCid )
	{
		if ( maxFine <= 0 )
			return ("err.hl2.fine.disabled", null);

		if ( isSelf )
			return ("err.hl2.fine.self", null);

		if ( !targetHasCid )
			return ("err.hl2.fine.no_cid", null);

		if ( amount < 1 || amount > maxFine )
			return ("err.hl2.fine.amount", new() { ["Max"] = maxFine.ToString() });

		if ( reason.Length < ReasonMinLength || reason.Length > ReasonMaxLength )
			return ("err.hl2.fine.reason", new() { ["Min"] = ReasonMinLength.ToString(), ["Max"] = ReasonMaxLength.ToString() });

		return null;
	}

	/// <summary>
	/// Fine <paramref name="target"/>. Fails without touching anything if the citizen can't pay the full amount.
	/// </summary>
	public async Task<WalletResult> Issue( PlayerContext officer, CharacterRecord target, int amount, string reason )
	{
		var wallet = officer.Server.Wallet;
		var me = officer.Character;
		if ( wallet is null || me is null )
			return WalletResult.Fail( "err.generic" );

		reason = CharacterValidator.NormalizeName( reason );
		var maxFine = officer.Server.Config?.Economy.MaxFine ?? 0;
		var cid = CidSystem.GetCid( target );
		var error = Check( amount, reason, maxFine, me.Id == target.Id, cid is not null );
		if ( error is not null )
			return WalletResult.Fail( error.Value.Key, error.Value.Args );

		var issuer = UnitNamingSystem.GetUnitName( me ) ?? me.Name;
		var result = wallet.TrySpend( target, amount, $"fine: {reason}", officer.Actor, "money.fine",
			new Dictionary<string, object?> { ["cid"] = cid, ["issuer"] = issuer, ["fineReason"] = reason } );
		if ( !result.Ok )
			return result;

		if ( DatafileSystem.Current is { } datafiles )
		{
			var text = Language.GetPhrase( "hl2.datafile.fine_entry", new Dictionary<string, object> { ["Amount"] = amount, ["Reason"] = reason } );
			await datafiles.Service.AppendSystemEntry( officer.Server, target, "infraction", text, author: issuer );
		}

		return result;
	}
}
