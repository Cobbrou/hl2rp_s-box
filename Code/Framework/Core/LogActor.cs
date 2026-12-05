#nullable enable

using System;

namespace Nexus;

/// <summary>
/// Who did something, or who it was done to, in a <see cref="LogEntry"/>. Null fields are unknown or not relevant.
/// </summary>
public sealed class LogActor
{
	public ulong? SteamId { get; set; }
	public Guid? CharacterId { get; set; }
	public string? Name { get; set; }

	public static LogActor FromConnection( Connection connection ) => new()
	{
		SteamId = connection.SteamId,
		Name = connection.Name
	};
}
