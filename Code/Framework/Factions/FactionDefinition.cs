#nullable enable

using System;

namespace Nexus.Factions;

/// <summary>
/// A faction as content (docs/03-factions-classes.md, docs/06-modele-donnees.md §5): one <c>.faction</c> file
/// per faction under <c>Assets/data/factions/</c>. Characters reference it by <see cref="Id"/>, never by path.
/// Classes and ranks live inside the faction file, since they only make sense within it.
/// </summary>
[AssetType( Name = "Nexus Faction", Extension = "faction", Category = "Nexus" )]
public sealed class FactionDefinition : GameResource
{
	/// <summary>
	/// Stable ID stored in saves, e.g. <c>hl2.citizen</c>. Never rename a published one.
	/// </summary>
	[Property] public string Id { get; set; } = "";

	/// <summary>
	/// Localization token, e.g. <c>#faction.hl2.citizen.name</c>.
	/// </summary>
	[Property] public string DisplayName { get; set; } = "";

	/// <summary>
	/// Localization token shown on the character creation screen.
	/// </summary>
	[Property] public string Description { get; set; } = "";

	[Property] public Color Color { get; set; } = Color.White;

	/// <summary>
	/// Shown first on the creation screen. Exactly one faction should be the default.
	/// </summary>
	[Property] public bool IsDefault { get; set; }

	/// <summary>
	/// Only accounts with a whitelist entry for this faction may create characters in it.
	/// </summary>
	[Property] public bool RequiresWhitelist { get; set; }

	/// <summary>
	/// Most characters one account may have in this faction (0 = no limit beyond the account slots).
	/// </summary>
	[Property] public int MaxCharactersPerAccount { get; set; }

	/// <summary>
	/// Members know each other's names without introducing themselves (docs/04-mecaniques.md §1.4), e.g. the PC.
	/// </summary>
	[Property] public bool MembersRecognizeEachOther { get; set; }

	/// <summary>
	/// Optional display-name template interpreted by the schema (e.g. <c>{city}.{rank}.{division}-{digits:3}</c>).
	/// </summary>
	[Property] public string NameFormat { get; set; } = "";

	/// <summary>
	/// Models offered at character creation. The chosen one is stored by path in the character.
	/// </summary>
	[Property] public List<Model> Models { get; set; } = new();

	/// <summary>
	/// Permission nodes every member of the faction gets.
	/// </summary>
	[Property] public List<string> Permissions { get; set; } = new();

	/// <summary>
	/// Free-form markers read by the schema, never by the framework, e.g. <c>hl2.cid</c> (members get a CID).
	/// Lets content opt into schema behaviour without the framework knowing about it.
	/// </summary>
	[Property] public List<string> Tags { get; set; } = new();

	public bool HasTag( string tag ) => Tags.Any( t => string.Equals( t, tag, StringComparison.OrdinalIgnoreCase ) );

	/// <summary>
	/// Periodic salary paid to active members of this faction (Amount = 0 disables salaries).
	/// </summary>
	[Property] public SalaryDefinition Salary { get; set; } = new();

	/// <summary>
	/// Items a member receives once, the first time they play in this faction (creation or <c>/setfaction</c>).
	/// </summary>
	[Property] public List<StartingItem> StartingItems { get; set; } = new();

	/// <summary>
	/// GameObject tags of the <see cref="SpawnPoint"/>s members appear at (first spawn and respawn), e.g.
	/// <c>spawn_cp</c>. Empty, or no matching point in the map = any spawn point.
	/// </summary>
	[Property] public List<string> SpawnTags { get; set; } = new();

	[Property] public List<ClassDefinition> Classes { get; set; } = new();

	/// <summary>
	/// Any order in the file; compare ranks by <see cref="RankDefinition.Order"/>. A new member gets the lowest one.
	/// </summary>
	[Property] public List<RankDefinition> Ranks { get; set; } = new();

	public ClassDefinition? FindClass( string? id )
	{
		return string.IsNullOrEmpty( id ) ? null : Classes.FirstOrDefault( c => string.Equals( c.Id, id, StringComparison.OrdinalIgnoreCase ) );
	}

	public RankDefinition? FindRank( string? id )
	{
		return string.IsNullOrEmpty( id ) ? null : Ranks.FirstOrDefault( r => string.Equals( r.Id, id, StringComparison.OrdinalIgnoreCase ) );
	}

	/// <summary>
	/// Effective salary amount and interval in minutes for a member holding <paramref name="rankId"/>.
	/// </summary>
	public (int Amount, int IntervalMinutes) GetSalary( string? rankId )
	{
		var interval = Salary?.IntervalMinutes ?? 0;
		var baseAmount = Salary?.Amount ?? 0;
		var rank = FindRank( rankId );
		var amount = rank is not null && rank.SalaryOverride >= 0 ? rank.SalaryOverride : baseAmount;
		return (Math.Max( 0, amount ), Math.Max( 0, interval ));
	}

	/// <summary>
	/// The rank a new member starts at, or null if the faction has no ranks.
	/// </summary>
	public RankDefinition? GetLowestRank() => Ranks.OrderBy( r => r.Order ).FirstOrDefault();

	/// <summary>
	/// Is <paramref name="modelPath"/> one of the models offered by this faction?
	/// </summary>
	public bool OffersModel( string? modelPath )
	{
		return !string.IsNullOrEmpty( modelPath )
			&& Models.Any( m => m is not null && string.Equals( m.ResourcePath, modelPath, StringComparison.OrdinalIgnoreCase ) );
	}

	protected override Bitmap CreateAssetTypeIcon( int width, int height )
	{
		return CreateSimpleAssetTypeIcon( "🚩", width, height, "#5b6b7a" );
	}
}
