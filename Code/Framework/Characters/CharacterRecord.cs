#nullable enable

using System;

namespace Nexus.Characters;

/// <summary>
/// Persisted character (docs/06-modele-donnees.md §2). Private: never put it in a [Sync].
/// Only the description (and the model) are public; the name is only shown through recognition.
/// </summary>
public sealed class CharacterRecord
{
	public const int CurrentSchemaVersion = 1;

	public int SchemaVersion { get; set; } = CurrentSchemaVersion;
	public Guid Id { get; set; } = Guid.NewGuid();
	public ulong OwnerSteamId { get; set; }

	public string Name { get; set; } = "";
	public string Description { get; set; } = "";

	/// <summary>
	/// Apparent age, cosmetic. 0 = not given.
	/// </summary>
	public int Age { get; set; }

	/// <summary>
	/// Height in centimetres, cosmetic. 0 = not given.
	/// </summary>
	public int HeightCm { get; set; }

	/// <summary>
	/// Free backstory, readable by staff only.
	/// </summary>
	public string Background { get; set; } = "";

	/// <summary>
	/// Model path, one of those offered by the faction or class.
	/// </summary>
	public string Model { get; set; } = "";

	/// <summary>
	/// Faction ID (<c>hl2.citizen</c>). Class and rank IDs are local to that faction.
	/// </summary>
	public string Faction { get; set; } = "";
	public string? Class { get; set; }
	public string? Rank { get; set; }

	public DateTime CreatedAt { get; set; }
	public DateTime? LastPlayedAt { get; set; }

	public CharacterStatus Status { get; set; } = CharacterStatus.Active;

	/// <summary>
	/// When the player deleted it. It can be restored until the grace period ends.
	/// </summary>
	public DateTime? DeletedAt { get; set; }

	/// <summary>
	/// When staff permakilled it (<see cref="CharacterStatus.Archived"/>), and why.
	/// </summary>
	public DateTime? ArchivedAt { get; set; }
	public string? ArchiveReason { get; set; }

	/// <summary>
	/// Last known position, saved when the player leaves or switches character. Null = faction spawn.
	/// </summary>
	public CharacterPosition? Position { get; set; }

	public float Health { get; set; } = 100;
	public int Wallet { get; set; }
	public Guid? InventoryId { get; set; }

	/// <summary>
	/// Characters this one knows, with the name they introduced themselves under (may be false).
	/// </summary>
	public Dictionary<Guid, string> Recognized { get; set; } = new();

	public List<Guid> Groups { get; set; } = new();

	/// <summary>
	/// Starting kits already given, so each one is given only once: the faction ID (<c>hl2.cp</c>) for
	/// <see cref="Factions.FactionDefinition.StartingItems"/>, <c>faction/class</c> (<c>hl2.cp/grid</c>) for class extras.
	/// </summary>
	public List<string> IssuedKits { get; set; } = new();

	/// <summary>
	/// Free storage for the schema, with prefixed keys (<c>hl2.cid</c>). The framework never reads these keys.
	/// </summary>
	public Dictionary<string, string> Data { get; set; } = new();

	/// <summary>
	/// Deleted and still within the grace period.
	/// </summary>
	public bool IsRestorable( DateTime now, TimeSpan grace )
	{
		return Status == CharacterStatus.Deleted && DeletedAt is not null && now - DeletedAt.Value < grace;
	}

	/// <summary>
	/// Shown in the character list and counted against slots: active, or deleted but restorable.
	/// </summary>
	public bool IsListed( DateTime now, TimeSpan grace )
	{
		return Status == CharacterStatus.Active || IsRestorable( now, grace );
	}
}
