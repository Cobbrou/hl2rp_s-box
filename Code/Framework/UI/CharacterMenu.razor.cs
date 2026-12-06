#nullable enable

using System;
using System.Text.Json;
using Nexus.Characters;
using Nexus.Factions;

namespace Nexus.UI;

/// <summary>
/// Character list, creation, 3D model preview, client options and rules screen (docs/07-ui-ux.md §1).
/// Shown while the player has no character in play. Never changes state itself: it sends requests through
/// <see cref="CharacterNet"/> and redraws from the state the host sends back.
/// </summary>
[Title( "Character Menu" ), Category( "Nexus" ), Icon( "groups" )]
public sealed partial class CharacterMenu
{
	enum MenuView
	{
		List,
		Create,
		Options,
		Rules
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

	UiPreferences? Prefs => UiPreferences.Current;
	int ChatSize => Prefs?.ChatFontSize ?? 15;
	bool HighContrast => Prefs?.HighContrast ?? false;
	bool ShowCrosshair => Prefs?.ShowCrosshair ?? true;
	bool ViewBob => Prefs?.ViewBob ?? true;
	bool PostProcessOn => Prefs?.PostProcessingEnabled ?? true;
	int AmbientStep => (int)MathF.Round( (Prefs?.AmbientVolume ?? 0.45f) * 4f ) * 25;

	CharacterSummary? SelectedCharacter => State?.Characters.FirstOrDefault( c => c.Id == SelectedId );

	string PreviewModelPath
	{
		get
		{
			if ( View == MenuView.Create )
				return DraftModel;

			if ( View == MenuView.List && SelectedCharacter is { } selected )
				return selected.Model;

			return "";
		}
	}

	string PreviewTitle
	{
		get
		{
			if ( View == MenuView.Create )
				return string.IsNullOrWhiteSpace( DraftName ) ? T( "ui.charmenu.preview_draft" ) : DraftName.Trim();

			return SelectedCharacter?.Name ?? "";
		}
	}

	string PreviewSubtitle
	{
		get
		{
			if ( View == MenuView.Create )
				return DraftFactionDefinition is not null ? T( DraftFactionDefinition.DisplayName ) : "";

			if ( SelectedCharacter is { } selected )
			{
				var faction = FindFaction( selected.Faction );
				return T( faction?.DisplayName ?? selected.Faction ) + RankLabel( faction, selected.Rank );
			}

			return "";
		}
	}

	protected override void OnUpdate()
	{
		var version = Client?.Version ?? -1;
		if ( version == lastVersion )
			return;

		var previous = lastVersion;
		lastVersion = version;
		if ( State is null )
			return;

		if ( previous >= 0 && View == MenuView.Create && State.Characters.Any( c => string.Equals( c.Name, CharacterValidator.NormalizeName( DraftName ), StringComparison.OrdinalIgnoreCase ) ) )
		{
			SelectedId = State.Characters.First( c => string.Equals( c.Name, CharacterValidator.NormalizeName( DraftName ), StringComparison.OrdinalIgnoreCase ) ).Id;
			View = MenuView.List;
		}

		if ( SelectedId != Guid.Empty && State.Characters.All( c => c.Id != SelectedId ) )
			SelectedId = Guid.Empty;

		// Auto-select the first active character so the 3D showcase is immediately populated.
		if ( SelectedId == Guid.Empty && State.Characters.Count > 0 )
		{
			var first = State.Characters.FirstOrDefault( c => !c.IsDeleted ) ?? State.Characters[0];
			SelectedId = first.Id;
		}
	}

	protected override int BuildHash()
	{
		return HashCode.Combine(
			Visible,
			Client?.Version ?? -1,
			View,
			SelectedId,
			ConfirmDeleteId,
			Prefs?.Version ?? 0,
			HashCode.Combine( DraftFaction, DraftModel, DraftName, DraftDescription.Length, FormError ) );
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
		CharacterNet.RequestCreate( NetJson.Serialize( request ) );
	}

	void SetChatSize( int size ) => Prefs?.SetChatFontSize( size );
	void ToggleHighContrast() => Prefs?.SetHighContrast( !HighContrast );
	void ToggleCrosshair() => Prefs?.SetShowCrosshair( !ShowCrosshair );
	void ToggleViewBob() => Prefs?.SetViewBob( !ViewBob );
	void TogglePostProcess() => Prefs?.SetPostProcessingEnabled( !PostProcessOn );
	void SetAmbientVolume( float volume ) => Prefs?.SetAmbientVolume( volume );

	static int ParseOrZero( string text ) => int.TryParse( text, out var value ) ? value : 0;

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

	static string Excerpt( string text ) => CharacterValidator.Excerpt( text, 140 );

	static string Local( DateTime? utc )
	{
		return utc is null ? "" : utc.Value.ToLocalTime().ToString( "dd/MM/yyyy HH:mm" );
	}
}
