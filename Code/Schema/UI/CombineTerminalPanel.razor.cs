#nullable enable

using System;
using Nexus.Characters;
using Nexus.HL2.Combine;
using Nexus.HL2.Identity;
using Sandbox.UI;

namespace Nexus.HL2.UI;

/// <summary>
/// Combine Terminal UI (docs/07-ui-ux.md §1 &amp; §2): cyan-on-dark monospace Overwatch interface for
/// searching/editing citizen datafiles, managing BOLs, monitoring active CP units and changing alert levels.
/// </summary>
[Title( "Combine Terminal Panel" ), Category( "Nexus HL2" ), Icon( "computer" )]
public sealed partial class CombineTerminalPanel
{
	public static bool IsAnyOpen => Game.ActiveScene?.Get<CombineTerminalPanel>()?.IsOpen ?? false;

	CombineTerminalClient? TerminalClient => CombineTerminalClient.Current;
	DatafileClient? Datafiles => DatafileClient.Current;
	AlertClient? Alerts => AlertClient.Current;

	CombineTerminalSessionSnapshot? Session => TerminalClient?.Session;
	DatafileSnapshot? ActiveDatafile => Datafiles?.ActiveDatafile;
	List<DatafileSummary> SearchResults => Datafiles?.SearchResults ?? new();
	List<DatafileSummary> BolList => Datafiles?.BolList ?? new();

	bool Visible => CharacterClient.Current is { InMenu: false };
	bool IsOpen => Visible && Session is not null;

	int ActiveTab { get; set; }
	TextEntry? SearchEntry { get; set; }
	TextEntry? NoteEntry { get; set; }

	AlertLevel CurrentAlert => Alerts?.Level ?? AlertLevel.CivilStability;
	string CurrentAlertColor => AlertLevelInfo.ColorHex( CurrentAlert );
	string CurrentAlertLabel => TranslateKey( AlertLevelInfo.LabelKey( CurrentAlert ) );
	string CurrentAlertDesc => TranslateKey( AlertLevelInfo.DescriptionKey( CurrentAlert ) );

	string SearchPlaceholder => TranslateKey( "hl2.terminal.search_placeholder" );
	string NotePlaceholder => TranslateKey( "hl2.terminal.note_placeholder" );

	protected override void OnUpdate()
	{
		if ( !IsOpen )
		{
			ActiveTab = 0;
			return;
		}

		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			Close();
		}
	}

	void Close()
	{
		CombineTerminalNet.RequestClose();
	}

	void StopPropagation( PanelEvent e )
	{
		e.StopPropagation();
	}

	void SetTab( int tab )
	{
		ActiveTab = tab;
		CombineAudio.PlayTerminalBeep( error: false );

		if ( tab == 1 )
			DatafileNet.RequestBolList();
		else if ( tab == 2 )
			CombineTerminalNet.RequestRefreshUnits();
	}

	void SubmitSearch()
	{
		var query = SearchEntry?.Text ?? "";
		CombineAudio.PlayTerminalBeep( error: false );
		DatafileNet.RequestSearch( query );
	}

	void OpenDatafile( string cid )
	{
		CombineAudio.PlayTerminalBeep( error: false );
		DatafileNet.RequestOpen( cid );
	}

	void JumpToDatafile( string cid )
	{
		ActiveTab = 0;
		OpenDatafile( cid );
	}

	void SubmitEntry( string type )
	{
		if ( ActiveDatafile is null )
			return;

		var text = NoteEntry?.Text?.Trim() ?? "";
		if ( text.Length < 2 )
		{
			CombineAudio.PlayTerminalBeep( error: true );
			return;
		}

		if ( NoteEntry is not null )
			NoteEntry.Text = "";

		CombineAudio.PlayTerminalBeep( error: false );
		DatafileNet.RequestAddEntry( ActiveDatafile.Cid, type, text );
	}

	void SubmitLoyalty( int delta )
	{
		if ( ActiveDatafile is null )
			return;

		var reason = NoteEntry?.Text?.Trim() ?? "";
		if ( reason.Length < 2 )
		{
			CombineAudio.PlayTerminalBeep( error: true );
			return;
		}

		if ( NoteEntry is not null )
			NoteEntry.Text = "";

		CombineAudio.PlayTerminalBeep( error: false );
		DatafileNet.RequestAdjustLoyalty( ActiveDatafile.Cid, delta, reason );
	}

	void SubmitFlag( string flag )
	{
		if ( ActiveDatafile is null )
			return;

		var reason = NoteEntry?.Text?.Trim() ?? "";
		if ( NoteEntry is not null )
			NoteEntry.Text = "";

		CombineAudio.PlayTerminalBeep( error: false );
		DatafileNet.RequestToggleFlag( ActiveDatafile.Cid, flag, reason );
	}

	void DeleteEntry( Guid entryId )
	{
		if ( ActiveDatafile is null )
			return;

		DatafileNet.RequestDeleteEntry( ActiveDatafile.Cid, entryId.ToString() );
	}

	void SelectAlert( AlertLevel level )
	{
		if ( Session is null || !Session.CanChangeAlert || level == CurrentAlert )
			return;

		AlertNet.RequestSetAlertLevel( (int)level );
	}

	void RefreshUnits()
	{
		CombineAudio.PlayTerminalBeep( error: false );
		CombineTerminalNet.RequestRefreshUnits();
	}

	static string BiosignalLabel( string status ) => status switch
	{
		"lost" => TranslateKey( "hl2.biosignal.lost" ),
		"unconscious" => TranslateKey( "hl2.biosignal.unconscious" ),
		_ => TranslateKey( "hl2.biosignal.active" )
	};

	static string TranslateToken( string token )
	{
		if ( string.IsNullOrEmpty( token ) )
			return "";

		var raw = token.StartsWith( '#' ) ? Language.GetPhrase( token[1..] ) : Language.GetPhrase( token );
		return string.IsNullOrEmpty( raw ) ? token : raw;
	}

	static string TranslateKey( string key )
	{
		var value = Language.GetPhrase( key );
		return string.IsNullOrEmpty( value ) ? key : value;
	}

	protected override int BuildHash()
	{
		return HashCode.Combine(
			IsOpen,
			ActiveTab,
			TerminalClient?.Version ?? -1,
			Datafiles?.Version ?? -1,
			Alerts?.Version ?? -1
		);
	}
}
