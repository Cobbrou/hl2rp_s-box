#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Interaction;
using Nexus.Inventory;
using Nexus.Items;
using Nexus.Items.Behaviors;
using Nexus.Player;

namespace Nexus.HL2.Identity;

/// <summary>
/// Issues the citizen ID (CID, docs/03-factions-classes.md §2.1, docs/04-mecaniques.md §4.1):
/// a unique 5-digit number stored in <c>Character.Data["hl2.cid"]</c>, a physical <c>hl2.cid</c> card item
/// issued once on first play (which can then be dropped, stolen or shown), and the contextual
/// "Show CID" E-interaction on other players. Hooked into the framework as a scene system.
/// </summary>
public sealed class CidSystem : GameObjectSystem<CidSystem>, ICharacterHooks, IInventoryHooks, IInteractionHooks
{
	public const string DataKey = "hl2.cid";
	public const string CardIssuedDataKey = "hl2.cid_card_issued";
	public const string CidItemId = "hl2.cid";
	public const string ShowCidOptionId = "hl2.show_cid";

	/// <summary>
	/// Faction tag (<see cref="Factions.FactionDefinition.Tags"/>) whose members get a CID.
	/// </summary>
	public const string FactionTag = "hl2.cid";

	public const int Min = 10000;
	public const int MaxExclusive = 100000;

	const int RandomAttempts = 64;

	/// <summary>
	/// Every CID ever issued, filled at startup from the stored characters. Host only.
	/// 🔍 Rebuilt only at server start: a hotload that recreates the system would forget it until restart.
	/// </summary>
	readonly HashSet<string> issued = new( StringComparer.Ordinal );

	public CidSystem( Scene scene ) : base( scene )
	{
	}

	public int IssuedCount => issued.Count;

	/// <summary>
	/// The CID number assigned to a character, or null if it has none.
	/// </summary>
	public static string? GetCid( CharacterRecord character )
	{
		return character.Data.TryGetValue( DataKey, out var cid ) && !string.IsNullOrEmpty( cid ) ? cid : null;
	}

	/// <summary>
	/// Find the first physical CID card carried in <paramref name="character"/>'s inventory (or nested bags).
	/// </summary>
	public static ItemInstance? FindCarriedCid( InventoryService inventory, CharacterRecord character )
	{
		return inventory.FindFirstItem( character,
			item => string.Equals( item.Definition, CidItemId, StringComparison.OrdinalIgnoreCase ) );
	}

	void ICharacterHooks.OnCharacterIndexed( CharacterRecord character )
	{
		if ( GetCid( character ) is { } cid )
			issued.Add( cid );
	}

	void ICharacterHooks.OnCharacterCreated( AccountSession account, CharacterRecord character )
	{
		IssueIfEligible( account, character );
	}

	/// <summary>
	/// Catch-up for characters created before their faction issued CIDs (saved right after the hook).
	/// </summary>
	void ICharacterHooks.OnCharacterLoaded( AccountSession account, CharacterRecord character )
	{
		IssueIfEligible( account, character );
	}

	void ICharacterHooks.OnCharacterFactionChanged( AccountSession account, CharacterRecord character, string previousFaction )
	{
		IssueIfEligible( account, character );

		var server = Scene.Get<NexusServer>();
		if ( server is not null && server.Resolve( account.Connection ) is { HasCharacter: true } ctx )
			_ = EnsureStarterCard( ctx );
	}

	Task IInventoryHooks.OnPrimaryInventoryAttached( PlayerContext ctx, InventoryRecord inventory )
	{
		return EnsureStarterCard( ctx );
	}

	void IInteractionHooks.CollectInteractionOptions( PlayerContext ctx, GameObject target, List<InteractionOption> options )
	{
		if ( !ctx.HasCharacter || ctx.Server.Inventory is null )
			return;

		if ( target.GetComponent<NexusPawn>() is null )
			return;

		if ( FindCarriedCid( ctx.Server.Inventory, ctx.Character! ) is null )
			return;

		options.Add( new InteractionOption
		{
			Id = ShowCidOptionId,
			LabelKey = "hl2.interact.show_cid",
			Order = 25
		} );
	}

	Task<(bool Handled, string? MessageKey)> IInteractionHooks.TryExecuteInteraction( PlayerContext ctx, GameObject target, string optionId )
	{
		if ( !string.Equals( optionId, ShowCidOptionId, StringComparison.OrdinalIgnoreCase ) )
			return Task.FromResult<(bool, string?)>( (false, null) );

		if ( !ctx.HasCharacter || ctx.Server.Inventory is null || ctx.Server.Items is null )
			return Task.FromResult<(bool, string?)>( (true, "err.generic") );

		var otherPawn = target.GetComponent<NexusPawn>();
		var targetConn = otherPawn?.GameObject.Network.Owner;
		if ( targetConn is null || !targetConn.IsActive || targetConn == ctx.Connection )
			return Task.FromResult<(bool, string?)>( (true, "err.command.target_no_pawn") );

		var cidItem = FindCarriedCid( ctx.Server.Inventory, ctx.Character! );
		var cidDef = ctx.Server.Items.Get( CidItemId );
		if ( cidItem is null || cidDef is null )
			return Task.FromResult<(bool, string?)>( (true, "err.hl2.no_cid_card") );

		CardBehavior.ShowCardWindow( ctx.Server, targetConn, cidDef, cidItem );

		var details = CardBehavior.FormatDetails( cidItem );
		ctx.Server.Notify( targetConn, "ui.item.card_shown_to_you", new Dictionary<string, string>
		{
			["Item"] = cidDef.DisplayName,
			["Details"] = details
		} );
		ctx.Notify( "ui.item.card_shown", new Dictionary<string, string>
		{
			["Item"] = cidDef.DisplayName,
			["Details"] = details
		} );

		var targetChar = ctx.Server.Characters?.GetActive( targetConn );
		ctx.Server.Logger?.Write( "hl2.cid.shown", $"{ctx.Character!.Name} showed CID ({details}) to {targetChar?.Name ?? targetConn.Name}",
			ctx.Actor,
			target: targetChar is not null ? new LogActor { SteamId = targetChar.OwnerSteamId, CharacterId = targetChar.Id, Name = targetChar.Name } : null,
			payload: new Dictionary<string, object?>
			{
				["instance"] = cidItem.Id,
				["cidNumber"] = cidItem.GetData( "number" ),
				["cidName"] = cidItem.GetData( "name" )
			} );

		return Task.FromResult<(bool, string?)>( (true, null) );
	}

	async Task EnsureStarterCard( PlayerContext ctx )
	{
		if ( !ctx.HasCharacter || ctx.Server.Inventory is null || ctx.Server.Items is null )
			return;

		var character = ctx.Character!;
		if ( character.Data.TryGetValue( CardIssuedDataKey, out var already ) && string.Equals( already, "true", StringComparison.OrdinalIgnoreCase ) )
			return;

		var cid = GetCid( character );
		if ( cid is null )
			return;

		// If the character already carries a CID card (e.g. granted manually), just mark as issued.
		if ( FindCarriedCid( ctx.Server.Inventory, character ) is not null )
		{
			character.Data[CardIssuedDataKey] = "true";
			if ( ctx.Server.Persistence is not null )
				await ctx.Server.Persistence.SaveCharacter( character );
			return;
		}

		if ( ctx.Server.Items.Get( CidItemId ) is null )
			return;

		var data = new Dictionary<string, string>
		{
			["number"] = cid,
			["name"] = character.Name,
			["issuedAt"] = DateTime.UtcNow.ToString( "yyyy-MM-dd" )
		};

		var result = await ctx.Server.Inventory.GiveItem( character, CidItemId, 1, actor: null, initialData: data );
		if ( !result.Ok )
			return;

		character.Data[CardIssuedDataKey] = "true";
		if ( ctx.Server.Persistence is not null )
			await ctx.Server.Persistence.SaveCharacter( character );

		ctx.Server.Logger?.Write( "hl2.cid.card_issued", $"Issued physical CID card #{cid} to {character.Name}",
			ctx.Actor,
			payload: new Dictionary<string, object?> { ["cid"] = cid, ["instance"] = result.Item?.Id } );
	}

	void IssueIfEligible( AccountSession account, CharacterRecord character )
	{
		if ( GetCid( character ) is not null )
			return;

		var server = Scene.Get<NexusServer>();
		var faction = server?.Factions?.Get( character.Faction );
		if ( server is null || faction is null || !faction.HasTag( FactionTag ) )
			return;

		var cid = Generate( Game.Random );
		if ( cid is null )
		{
			server.Logger?.Write( "hl2.cid.exhausted", $"No CID left for {character.Name}: all {MaxExclusive - Min} numbers are taken" );
			return;
		}

		character.Data[DataKey] = cid;
		issued.Add( cid );

		server.Logger?.Write( "hl2.cid.issued", $"CID {cid} issued to {character.Name}",
			new LogActor { SteamId = character.OwnerSteamId, CharacterId = character.Id, Name = character.Name },
			payload: new Dictionary<string, object?> { ["cid"] = cid, ["faction"] = character.Faction } );

		server.Notify( account.Connection, "hl2.cid.issued", new() { ["Cid"] = cid } );
	}

	/// <summary>
	/// A 5-digit number not issued yet, or null if none is left. Random first, so numbers say nothing
	/// about creation order; then a scan once the range gets crowded.
	/// </summary>
	public string? Generate( Random random )
	{
		for ( var i = 0; i < RandomAttempts; i++ )
		{
			var candidate = random.Next( Min, MaxExclusive ).ToString( System.Globalization.CultureInfo.InvariantCulture );
			if ( !issued.Contains( candidate ) )
				return candidate;
		}

		var start = random.Next( Min, MaxExclusive );
		for ( var offset = 0; offset < MaxExclusive - Min; offset++ )
		{
			var number = Min + (start - Min + offset) % (MaxExclusive - Min);
			var candidate = number.ToString( System.Globalization.CultureInfo.InvariantCulture );
			if ( !issued.Contains( candidate ) )
				return candidate;
		}

		return null;
	}
}
