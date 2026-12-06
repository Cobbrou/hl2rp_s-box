#nullable enable

namespace Nexus.Economy;

/// <summary>
/// Outcome of a wallet or economy operation on the host.
/// </summary>
public readonly struct WalletResult
{
	public bool Ok { get; init; }
	public int Balance { get; init; }
	public string? MessageKey { get; init; }
	public Dictionary<string, string>? Args { get; init; }

	public static WalletResult Success( int balance, string? messageKey = null, Dictionary<string, string>? args = null )
	{
		return new WalletResult { Ok = true, Balance = balance, MessageKey = messageKey, Args = args };
	}

	public static WalletResult Fail( string messageKey, Dictionary<string, string>? args = null, int balance = 0 )
	{
		return new WalletResult { Ok = false, Balance = balance, MessageKey = messageKey, Args = args };
	}
}
