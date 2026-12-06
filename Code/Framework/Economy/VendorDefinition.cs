#nullable enable

using System;

namespace Nexus.Economy;

/// <summary>
/// Vendor catalog and access rules as data (docs/04-mecaniques.md §5.3, docs/05-architecture.md §4):
/// one <c>.vendor</c> file per vendor archetype under <c>Assets/data/vendors/</c>.
/// </summary>
[AssetType( Name = "Nexus Vendor", Extension = "vendor", Category = "Nexus" )]
public sealed class VendorDefinition : GameResource
{
	/// <summary>
	/// Stable content ID referenced by <see cref="WorldVendor.DefinitionId"/>, e.g. <c>hl2.city_vendor</c>.
	/// </summary>
	[Property] public string Id { get; set; } = "";

	/// <summary>
	/// Localization token shown in the HUD and vendor header.
	/// </summary>
	[Property] public string DisplayName { get; set; } = "";

	/// <summary>
	/// Localization token shown as the vendor's subtitle.
	/// </summary>
	[Property] public string Description { get; set; } = "";

	/// <summary>
	/// Faction IDs allowed to trade with this vendor. Empty = all factions allowed.
	/// </summary>
	[Property] public List<string> AllowedFactions { get; set; } = new();

	/// <summary>
	/// Permission nodes required to trade (all must match). Empty = none required.
	/// </summary>
	[Property] public List<string> RequiredPermissions { get; set; } = new();

	/// <summary>
	/// Free-form markers read by schema hooks (<see cref="IVendorHooks"/>), e.g. <c>hl2.min_status:loyalist</c>.
	/// </summary>
	[Property] public List<string> Tags { get; set; } = new();

	[Property] public List<VendorItemEntry> Items { get; set; } = new();

	public bool HasTag( string tag ) => Tags.Any( t => string.Equals( t, tag, StringComparison.OrdinalIgnoreCase ) );

	public VendorItemEntry? FindEntry( string itemId )
	{
		return Items.FirstOrDefault( i => string.Equals( i.ItemId, itemId, StringComparison.OrdinalIgnoreCase ) );
	}

	protected override Bitmap CreateAssetTypeIcon( int width, int height )
	{
		return CreateSimpleAssetTypeIcon( "🛒", width, height, "#6f7d65" );
	}
}
