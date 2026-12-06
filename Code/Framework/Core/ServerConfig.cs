#nullable enable

using Nexus.Characters;
using Nexus.Chat;
using Nexus.Economy;
using Nexus.Inventory;
using Nexus.Player;

namespace Nexus;

/// <summary>
/// Operator configuration, stored as <c>config.json</c> by the persistence provider.
/// Written with defaults on first start so the operator has something to edit.
/// </summary>
public sealed class ServerConfig
{
	public const int CurrentSchemaVersion = 1;

	public int SchemaVersion { get; set; } = CurrentSchemaVersion;

	/// <summary>
	/// SteamIDs with the owner role. The owner role can only be granted here, never in game.
	/// </summary>
	public List<ulong> Owners { get; set; } = new();

	/// <summary>
	/// Account roles and the permission nodes they grant. Missing from the file = defaults.
	/// </summary>
	public List<RoleDefinition> Roles { get; set; } = RoleDefinition.CreateDefaults();

	/// <summary>
	/// Character creation rules and timings.
	/// </summary>
	public CharacterSettings Characters { get; set; } = new();

	/// <summary>
	/// Chat ranges, cooldowns and disabled classes.
	/// </summary>
	public ChatSettings Chat { get; set; } = new();

	/// <summary>
	/// Inventory dimensions, interaction distances and ground-item cleanup timing.
	/// </summary>
	public InventorySettings Inventory { get; set; } = new();

	/// <summary>
	/// Starting tokens, gain alerts and currency item configuration.
	/// </summary>
	public EconomySettings Economy { get; set; } = new();

	/// <summary>
	/// Respawn delays and items lost on death.
	/// </summary>
	public DeathSettings Death { get; set; } = new();

	/// <summary>
	/// Host-side movement consistency checks (speed, teleport), logged and never blocking.
	/// </summary>
	public MovementSettings Movement { get; set; } = new();

	/// <summary>
	/// Fall damage computed on the host.
	/// </summary>
	public FallDamageSettings FallDamage { get; set; } = new();
}
