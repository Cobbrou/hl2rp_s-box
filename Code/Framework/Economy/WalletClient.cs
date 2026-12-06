#nullable enable

namespace Nexus.Economy;

/// <summary>
/// Client-side copy of the active character's token wallet. Replicated privately from the host via
/// <see cref="WalletNet"/> — never synced publicly. Added to the NexusServer object on every machine.
/// </summary>
[Title( "Wallet Client" ), Category( "Nexus" ), Icon( "account_balance_wallet" )]
public sealed class WalletClient : Component
{
	public static WalletClient? Current => Game.ActiveScene?.Get<WalletClient>();

	public int Balance { get; private set; }
	public int Version { get; private set; }

	internal void ApplyBalance( int balance )
	{
		if ( Balance == balance && Version > 0 )
			return;

		Balance = balance;
		Version++;
	}
}
