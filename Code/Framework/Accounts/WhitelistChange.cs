namespace Nexus.Accounts;

/// <summary>
/// Outcome of <see cref="AccountService.SetWhitelist"/>.
/// </summary>
public enum WhitelistChange
{
	Granted,
	Revoked,
	AlreadyGranted,
	NotGranted,
	AccountNotFound,
	Failed
}
