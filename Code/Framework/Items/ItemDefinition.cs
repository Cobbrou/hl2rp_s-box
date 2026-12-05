#nullable enable

using System;

namespace Nexus.Items;

/// <summary>
/// An item type as content (docs/04-mecaniques.md §3.2, docs/06-modele-donnees.md §4): one <c>.item</c> file
/// per item under <c>Assets/data/items/</c>. Instances and saves reference it by <see cref="Id"/>, never by path.
/// </summary>
[AssetType( Name = "Nexus Item", Extension = "item", Category = "Nexus" )]
public sealed class ItemDefinition : GameResource
{
	/// <summary>
	/// Stable content ID stored in saves, e.g. <c>hl2.water</c>. Never rename a published one.
	/// </summary>
	[Property] public string Id { get; set; } = "";

	/// <summary>
	/// Localization token for the item name, e.g. <c>#item.hl2.water.name</c>.
	/// </summary>
	[Property] public string DisplayName { get; set; } = "";

	/// <summary>
	/// Localization token for the tooltip description, e.g. <c>#item.hl2.water.desc</c>.
	/// </summary>
	[Property] public string Description { get; set; } = "";

	/// <summary>
	/// 3D model spawned when the item is dropped in the world.
	/// </summary>
	[Property] public Model? Model { get; set; }

	/// <summary>
	/// Uniform scale applied to the world prop (useful for placeholder geometry).
	/// </summary>
	[Property] public float WorldScale { get; set; } = 0.25f;

	/// <summary>
	/// Optional tint applied to the world prop and as an accent in the inventory grid when no icon is set.
	/// </summary>
	[Property] public Color Tint { get; set; } = Color.White;

	/// <summary>
	/// Optional 2D icon shown in the inventory grid.
	/// </summary>
	[Property] public Texture? Icon { get; set; }

	/// <summary>
	/// Width in inventory grid cells (at least 1).
	/// </summary>
	[Property] public int Width { get; set; } = 1;

	/// <summary>
	/// Height in inventory grid cells (at least 1).
	/// </summary>
	[Property] public int Height { get; set; } = 1;

	/// <summary>
	/// Maximum stack size in one grid slot. 1 = not stackable.
	/// </summary>
	[Property] public int MaxStack { get; set; } = 1;

	/// <summary>
	/// Logical category (e.g. <c>food</c>, <c>weapon</c>, <c>ammo</c>, <c>container</c>, <c>card</c>, <c>junk</c>).
	/// </summary>
	[Property] public string Category { get; set; } = "misc";

	/// <summary>
	/// Reference value in tokens for vendors and economy balancing.
	/// </summary>
	[Property] public int BasePrice { get; set; }

	/// <summary>
	/// Name of the <see cref="ItemBehavior"/> class handling this item's actions (e.g. <c>Consumable</c>, <c>Weapon</c>).
	/// </summary>
	[Property] public string Behavior { get; set; } = "Junk";

	/// <summary>
	/// Key-value parameters read by the behavior (e.g. <c>heal</c>, <c>clipSize</c>, <c>ammoType</c>, <c>width</c>, <c>height</c>).
	/// </summary>
	[Property] public Dictionary<string, string> BehaviorParams { get; set; } = new();

	/// <summary>
	/// Free-form flags such as <c>illegal</c> or <c>faction:hl2.cp</c>.
	/// </summary>
	[Property] public List<string> Flags { get; set; } = new();

	public bool IsStackable() => MaxStack > 1;

	public bool HasFlag( string flag )
	{
		return Flags.Any( f => string.Equals( f, flag, StringComparison.OrdinalIgnoreCase ) );
	}

	public string? GetParam( string key )
	{
		if ( BehaviorParams is null )
			return null;

		foreach ( var (k, v) in BehaviorParams )
		{
			if ( string.Equals( k, key, StringComparison.OrdinalIgnoreCase ) )
				return v;
		}

		return null;
	}

	public int GetIntParam( string key, int fallback = 0 )
	{
		var raw = GetParam( key );
		return int.TryParse( raw, out var value ) ? value : fallback;
	}

	public float GetFloatParam( string key, float fallback = 0f )
	{
		var raw = GetParam( key );
		return float.TryParse( raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value )
			? value
			: fallback;
	}

	public bool GetBoolParam( string key, bool fallback = false )
	{
		var raw = GetParam( key );
		return bool.TryParse( raw, out var value ) ? value : fallback;
	}

	protected override Bitmap CreateAssetTypeIcon( int width, int height )
	{
		return CreateSimpleAssetTypeIcon( "📦", width, height, "#6c7a5b" );
	}
}
