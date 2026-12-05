#nullable enable

using System;

namespace Nexus.Items;

/// <summary>
/// A concrete item sitting in an inventory or on the ground (docs/06-modele-donnees.md §3).
/// Every live instance carries a unique <see cref="Id"/> used for tracking and duplication detection.
/// </summary>
public sealed class ItemInstance
{
	public Guid Id { get; set; } = Guid.NewGuid();

	/// <summary>
	/// Stable ID of the <see cref="ItemDefinition"/>, e.g. <c>hl2.water</c>.
	/// </summary>
	public string Definition { get; set; } = "";

	public int X { get; set; }
	public int Y { get; set; }

	/// <summary>
	/// Stack count. Always 1 when the definition is not stackable.
	/// </summary>
	public int Quantity { get; set; } = 1;

	/// <summary>
	/// Per-instance state (ammo count, CID number, innerInventoryId, equipped flag…).
	/// </summary>
	public Dictionary<string, string> Data { get; set; } = new();

	public string? GetData( string key )
	{
		return Data.TryGetValue( key, out var value ) ? value : null;
	}

	public int GetInt( string key, int fallback = 0 )
	{
		return Data.TryGetValue( key, out var raw ) && int.TryParse( raw, out var value ) ? value : fallback;
	}

	public bool GetBool( string key )
	{
		return Data.TryGetValue( key, out var raw ) && bool.TryParse( raw, out var value ) && value;
	}

	public void SetData( string key, string value )
	{
		Data[key] = value;
	}

	public bool RemoveData( string key )
	{
		return Data.Remove( key );
	}

	/// <summary>
	/// Deep copy for network snapshots or serialization. Never insert a copy into a live inventory alongside the original.
	/// </summary>
	public ItemInstance Copy()
	{
		return new ItemInstance
		{
			Id = Id,
			Definition = Definition,
			X = X,
			Y = Y,
			Quantity = Quantity,
			Data = new Dictionary<string, string>( Data )
		};
	}
}
