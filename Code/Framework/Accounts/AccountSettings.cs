namespace Nexus.Accounts;

/// <summary>
/// Per-account preferences stored with the <see cref="AccountRecord"/>.
/// </summary>
public sealed class AccountSettings
{
	public string Language { get; set; } = "fr";
}
