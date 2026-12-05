#nullable enable

using System;
using System.Text.Json;
using Nexus.Characters;
using Nexus.Factions;

namespace Nexus.UI;

/// <summary>
/// Character list, creation and deletion (docs/07-ui-ux.md §1). Shown while the player has no character
/// in play. Never changes state itself: it sends requests through <see cref="CharacterNet"/> and redraws
/// from the state the host sends back. Field checks here are only hints; the host checks again.
/// </summary>
[Title( "Character Menu" ), Category( "Nexus" ), Icon( "groups" )]
public sealed partial class CharacterMenu
{
	enum MenuView
	{
		List,
		Create
	}

	MenuView View { get; set; } = MenuView.List;
	Guid SelectedId { get; set; }
	Guid ConfirmDeleteId { get; set; }

	string DraftFaction { get; set; } = "";
	string DraftModel { get; set; } = "";
	string DraftName { get; set; } = "";
	string DraftDescription { get; set; } = "";
	string DraftAge { get; set; } = "";
	string DraftHeight { get; set; } = "";
	string DraftBackground { get; set; } = "";
	string? FormError { get; set; }
	Dictionary<string, string>? FormErrorArgs { get; set; }

	int lastVersion = -1;

	CharacterClient? Client => CharacterClient.Current;
	CharacterMenuState? State => Client?.State;
	bool Visible => Client is not null && Client.InMenu;
	FactionRegistry? Factions => NexusServer.Current?.Factions;
	FactionDefinition? DraftFactionDefinition => FindFaction( DraftFaction );

	protected override void OnUpdate()
	{
		// A new state from the host: a creation succeeded or the list changed.
		var version = Client?.Version ?? -1;
		if ( version == lastVersion )
			return;

		var previous = lastVersion;
		lastVersion = version;
		if ( previous < 0 || State is null )
			return;

		if ( View == MenuView.Create && State.Characters.Any( c => string.Equals( c.Name, CharacterValidator.NormalizeName( DraftName ), StringComparison.OrdinalIgnoreCase ) ) )
		{
			SelectedId = State.Characters.First( c => string.Equals( c.Name, CharacterValidator.NormalizeName( DraftName ), StringComparison.OrdinalIgnoreCase ) ).Id;
			View = MenuView.List;
		}

		if ( SelectedId != Guid.Empty && State.Characters.All( c => c.Id != SelectedId ) )
			SelectedId = Guid.Empty;
	}

	protected override int BuildHash()
	{
		return HashCode.Combine( Visible, Client?.Version ?? -1, View, SelectedId, ConfirmDeleteId,
			HashCode.Combine( DraftFaction, DraftModel, DraftDescription.Length, FormError ) );
	}

	FactionDefinition? FindFaction( string? id ) => Factions?.Get( id );

	void Select( Guid id )
	{
		if ( SelectedId != id )
			ConfirmDeleteId = Guid.Empty;
		SelectedId = id;
	}

	void OpenCreate()
	{
		if ( State is null )
			return;

		FormError = null;
		var first = State.Factions.FirstOrDefault( f => f.DeniedReason is null );
		if ( first is not null && FindFaction( DraftFaction ) is null )
			PickFaction( first );
		View = MenuView.Create;
	}

	void PickFaction( FactionOption option )
	{
		if ( option.DeniedReason is not null )
		{
			FormError = option.DeniedReason;
			FormErrorArgs = null;
			return;
		}

		DraftFaction = option.Id;
		FormError = null;

		var faction = FindFaction( option.Id );
		if ( faction is not null && !faction.OffersModel( DraftModel ) )
			DraftModel = faction.Models.FirstOrDefault( m => m is not null )?.ResourcePath ?? "";
	}

	void ConfirmDelete( Guid id )
	{
		ConfirmDeleteId = Guid.Empty;
		CharacterNet.RequestDelete( id.ToString() );
	}

	void SubmitCreate()
	{
		if ( State is null )
			return;

		var request = new CharacterCreateRequest
		{
			Name = CharacterValidator.NormalizeName( DraftName ),
			Description = CharacterValidator.NormalizeText( DraftDescription ),
			Background = CharacterValidator.NormalizeText( DraftBackground ),
			Faction = DraftFaction,
			Model = DraftModel,
			Age = ParseOrZero( DraftAge ),
			HeightCm = ParseOrZero( DraftHeight )
		};

		// Same checks as the host, for an immediate answer. The host remains the judge.
		var error = CharacterValidator.CheckName( request.Name, State.Rules ) ?? CharacterValidator.CheckDetails( request, State.Rules );
		if ( error is null && FindFaction( request.Faction ) is null )
			error = "err.character.faction_missing";
		if ( error is null && !(FindFaction( request.Faction )?.OffersModel( request.Model ) ?? false) )
			error = "err.character.bad_model";

		if ( error is not null )
		{
			FormError = error;
			FormErrorArgs = CharacterValidator.LimitArgs( State.Rules );
			return;
		}

		FormError = null;
		CharacterNet.RequestCreate( JsonSerializer.Serialize( request ) );
	}

	static int ParseOrZero( string text ) => int.TryParse( text, out var value ) ? value : 0;

	/// <summary>
	/// Translate a token (with or without the leading #), filling {Placeholders} from <paramref name="args"/>.
	/// </summary>
	static string T( string key, Dictionary<string, string>? args = null )
	{
		if ( string.IsNullOrEmpty( key ) )
			return "";

		var data = args?.ToDictionary( p => p.Key, p => (object)p.Value );
		return Language.GetPhrase( key.TrimStart( '#' ), data );
	}

	static Dictionary<string, string> Args( params string[] pairs )
	{
		var args = new Dictionary<string, string>();
		for ( var i = 0; i + 1 < pairs.Length; i += 2 )
			args[pairs[i]] = pairs[i + 1];
		return args;
	}

	static Dictionary<string, string> Limits( string minName, int min, string maxName, int max )
	{
		return Args( minName, min.ToString(), maxName, max.ToString() );
	}

	static string RankLabel( FactionDefinition? faction, string? rankId )
	{
		var rank = faction?.FindRank( rankId );
		return rank is null ? "" : " · " + T( rank.DisplayName );
	}

	static string ModelLabel( string path )
	{
		var name = path.Split( '/' ).LastOrDefault() ?? path;
		var dot = name.LastIndexOf( '.' );
		return dot > 0 ? name[..dot] : name;
	}

	static string Excerpt( string text )
	{
		const int max = 140;
		var line = text.Replace( '\n', ' ' );
		return line.Length <= max ? line : line[..max].TrimEnd() + "…";
	}

	static string Local( DateTime? utc )
	{
		return utc is null ? "" : utc.Value.ToLocalTime().ToString( "dd/MM/yyyy HH:mm" );
	}
}
