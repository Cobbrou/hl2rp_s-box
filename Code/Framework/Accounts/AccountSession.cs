#nullable enable

using System;

namespace Nexus.Accounts;

/// <summary>
/// A connected player whose account is loaded. Host only.
/// </summary>
public sealed class AccountSession
{
	public Connection Connection { get; }
	public AccountRecord Account { get; }
	public DateTime ConnectedAt { get; }

	public AccountSession( Connection connection, AccountRecord account, DateTime connectedAt )
	{
		Connection = connection;
		Account = account;
		ConnectedAt = connectedAt;
	}
}
