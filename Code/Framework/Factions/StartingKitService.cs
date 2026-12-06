#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Characters;
using Nexus.Inventory;
using Nexus.Items;

namespace Nexus.Factions;

/// <summary>
/// Gives starting kits (docs/04-mecaniques.md §1.1): the faction's <see cref="FactionDefinition.StartingItems"/>
/// and the class's <see cref="ClassDefinition.ExtraItems"/>, once per kit, recorded in
/// <see cref="CharacterRecord.IssuedKits"/>. Runs on first play, after <c>/setfaction</c> and after <c>/setclass</c>.
/// Leaving a faction keeps the items and the record (no farming by switching back and forth). Host only.
/// </summary>
public sealed class StartingKitService
{
	readonly FactionRegistry factions;
	readonly ItemRegistry items;
	readonly InventoryService inventory;
	readonly NexusLogger logger;
	readonly Action<Connection, string, Dictionary<string, string>?> notify;

	public StartingKitService( FactionRegistry factions, ItemRegistry items, InventoryService inventory, NexusLogger logger,
		Action<Connection, string, Dictionary<string, string>?> notify )
	{
		this.factions = factions;
		this.items = items;
		this.inventory = inventory;
		this.logger = logger;
		this.notify = notify;
	}

	/// <summary>
	/// Kit key of a faction's starting items.
	/// </summary>
	public static string FactionKitKey( string factionId ) => factionId.ToLowerInvariant();

	/// <summary>
	/// Kit key of a class's extra items.
	/// </summary>
	public static string ClassKitKey( string factionId, string classId ) => $"{factionId}/{classId}".ToLowerInvariant();

	/// <summary>
	/// Content problems (unknown item, bad quantity), to log at startup.
	/// </summary>
	public IEnumerable<string> Validate()
	{
		foreach ( var faction in factions.All )
		{
			foreach ( var problem in ValidateList( faction.StartingItems, $"faction {faction.Id} StartingItems" ) )
				yield return problem;

			foreach ( var cls in faction.Classes )
			{
				foreach ( var problem in ValidateList( cls.ExtraItems, $"faction {faction.Id} class {cls.Id} ExtraItems" ) )
					yield return problem;
			}
		}
	}

	IEnumerable<string> ValidateList( List<StartingItem>? list, string where )
	{
		if ( list is null )
			yield break;

		foreach ( var entry in list )
		{
			if ( entry is null || items.Get( entry.Item ) is null )
				yield return $"{where}: unknown item '{entry?.Item}'";
			else if ( entry.Quantity < 1 )
				yield return $"{where}: quantity of {entry.Item} must be at least 1";
		}
	}

	/// <summary>
	/// Give every kit <paramref name="character"/> is due and hasn't received yet. The caller saves the character.
	/// <paramref name="connection"/> (if online) is told what happened.
	/// </summary>
	public async Task IssuePending( CharacterRecord character, Connection? connection )
	{
		var faction = factions.Get( character.Faction );
		if ( faction is null )
			return;

		await IssueKit( character, connection, FactionKitKey( faction.Id ), faction.StartingItems );

		var cls = faction.FindClass( character.Class );
		if ( cls is not null )
			await IssueKit( character, connection, ClassKitKey( faction.Id, cls.Id ), cls.ExtraItems );
	}

	async Task IssueKit( CharacterRecord character, Connection? connection, string key, List<StartingItem>? entries )
	{
		if ( character.IssuedKits.Contains( key, StringComparer.OrdinalIgnoreCase ) )
			return;

		var valid = entries?.Where( e => e is not null && e.Quantity >= 1 && items.Get( e.Item ) is not null ).ToList() ?? new();
		if ( valid.Count == 0 )
			return;

		// Recorded first: a kit is never given twice, even if a later step fails. Missing items are logged for staff.
		character.IssuedKits.Add( key );

		var given = new Dictionary<string, int>();
		var missing = new Dictionary<string, int>();
		foreach ( var entry in valid )
		{
			var result = await inventory.GiveItem( character, entry.Item, entry.Quantity, actor: null );
			var count = !result.Ok ? 0
				: result.Args is not null && result.Args.TryGetValue( "Given", out var g ) && int.TryParse( g, out var n ) ? n
				: entry.Quantity;

			if ( count > 0 )
				given[entry.Item] = given.GetValueOrDefault( entry.Item ) + count;
			if ( count < entry.Quantity )
				missing[entry.Item] = missing.GetValueOrDefault( entry.Item ) + entry.Quantity - count;
		}

		// Items first, then the character (saved by the caller): a crash in between loses the kit rather than duplicating it.
		await inventory.SaveDirty();

		logger.Write( "character.kit_issued", $"Starting kit {key} given to {character.Name}" + (missing.Count > 0 ? $" ({missing.Values.Sum()} item(s) did not fit)" : ""),
			null,
			new LogActor { SteamId = character.OwnerSteamId, CharacterId = character.Id, Name = character.Name },
			new Dictionary<string, object?> { ["kit"] = key, ["given"] = given, ["missing"] = missing } );

		if ( connection is null || !connection.IsActive )
			return;

		if ( given.Count > 0 )
			notify( connection, "ui.kit.issued", new() { ["Count"] = given.Values.Sum().ToString() } );

		// Item names are tokens, translated on the client only when an argument is a token on its own: one line each.
		foreach ( var (item, count) in missing )
			notify( connection, "ui.kit.missing", new() { ["Item"] = items.Get( item )?.DisplayName ?? item, ["Count"] = count.ToString() } );
	}
}
