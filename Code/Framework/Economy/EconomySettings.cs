#nullable enable

namespace Nexus.Economy;

/// <summary>
/// Server configuration for the economy and wallet subsystem (docs/04-mecaniques.md §5, docs/08-administration.md §6).
/// </summary>
public sealed class EconomySettings
{
	/// <summary>
	/// Tokens granted to a brand-new character on creation.
	/// </summary>
	public int StartingTokens { get; set; } = 20;

	/// <summary>
	/// If a single account gains more than this many tokens within one hour, emit a <c>money.gain_alert</c> log
	/// and notify online staff with <c>nexus.admin.logs</c> (0 = disabled).
	/// </summary>
	public int HourlyGainAlertThreshold { get; set; } = 500;

	/// <summary>
	/// Optional item definition ID used when withdrawing tokens into inventory.
	/// When empty, the first registered item with the <c>Currency</c> behavior is used.
	/// </summary>
	public string CurrencyItemId { get; set; } = "";

	/// <summary>
	/// Largest fine an officer may issue in one go, in tokens (schema fine commands, e.g. <c>/fine</c>). 0 = fines disabled.
	/// Fined tokens are destroyed: fines are a token sink (docs/04-mecaniques.md §5).
	/// </summary>
	public int MaxFine { get; set; } = 200;
}
