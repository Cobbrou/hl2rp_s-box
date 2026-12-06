#nullable enable

using System;
using Nexus.Admin;
using Nexus.Chat;
using Sandbox.UI;

namespace Nexus.UI;

/// <summary>
/// Minimal P0 admin panel (docs/07-ui-ux.md §1, docs/08-administration.md §3), toggled with <c>F4</c>
/// (<c>AdminPanel</c>). It opens only once the host has sent a snapshot, i.e. for staff holding
/// <see cref="AdminNet.PanelNode"/>. Actions are typed as commands (<c>/kick #id reason</c>), so the host
/// checks and logs them exactly as if they were typed in the chat.
/// </summary>
[Title( "Admin Panel" ), Category( "Nexus" ), Icon( "admin_panel_settings" )]
public sealed partial class AdminPanel
{
	public const string ToggleAction = "AdminPanel";
	const string PlayersTab = "players";
	const string LogsTab = "logs";
	const float RefreshSeconds = 2f;
	const float ConfirmSeconds = 3f;

	public static bool IsAnyOpen => Game.ActiveScene?.Get<AdminPanel>()?.IsOpen ?? false;

	AdminClient? Client => AdminClient.Current;
	AdminPanelSnapshot? Snapshot => Client?.Snapshot;
	List<AdminLogLine> Logs => Client?.Logs ?? new();

	bool IsOpen { get; set; }
	string Tab { get; set; } = PlayersTab;
	string? SelectedId { get; set; }
	string Reason { get; set; } = "";
	string Duration { get; set; } = "1d";
	string LogFilter { get; set; } = "";

	/// <summary>
	/// Action waiting for its second click, or null. Sanctions need two clicks within <see cref="ConfirmSeconds"/>.
	/// </summary>
	string? Confirming { get; set; }
	TimeSince sinceConfirm;
	TimeSince sinceRefresh;
	TimeSince sinceToggle;

	bool HighContrast => UiPreferences.Current?.HighContrast ?? false;
	bool HasReason => !string.IsNullOrWhiteSpace( Reason );

	AdminPlayerRow? Selected => Snapshot?.Players.FirstOrDefault( p => p.ConnectionId == SelectedId );

	string OnlineLabel => Language.GetPhrase( "ui.admin.online", new Dictionary<string, object> { ["Count"] = Snapshot?.Players.Count ?? 0 } );

	protected override void OnUpdate()
	{
		var client = Client;
		if ( client is null )
			return;

		// Host-driven open (/logs) or the first snapshot after F4.
		if ( client.TakeOpenRequest() is { } request )
			Open( request.Tab, request.Filter );

		if ( !Chatbox.IsAnyOpen && sinceToggle > 0.25f && Input.Pressed( ToggleAction ) )
		{
			sinceToggle = 0;
			if ( IsOpen )
			{
				IsOpen = false;
			}
			else
			{
				client.AwaitingOpen = true;
				AdminNet.RequestSnapshot();
			}
		}

		if ( !IsOpen )
			return;

		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			IsOpen = false;
			return;
		}

		if ( Confirming is not null && sinceConfirm > ConfirmSeconds )
			Confirming = null;

		if ( sinceRefresh > RefreshSeconds && Tab == PlayersTab )
		{
			sinceRefresh = 0;
			AdminNet.RequestSnapshot();
		}
	}

	void Open( string tab, string filter )
	{
		IsOpen = true;
		Confirming = null;
		sinceRefresh = 0;

		if ( tab == LogsTab )
		{
			LogFilter = filter;
			Tab = LogsTab;
			AdminNet.RequestLogs( LogFilter );
			if ( Snapshot is null )
				AdminNet.RequestSnapshot();
		}
		else
		{
			Tab = PlayersTab;
		}
	}

	void Close()
	{
		IsOpen = false;
		Confirming = null;
	}

	void SwitchTab( string tab )
	{
		Tab = tab;
		Confirming = null;
		if ( tab == LogsTab )
			RefreshLogs();
		else
			AdminNet.RequestSnapshot();
	}

	void Select( string connectionId )
	{
		SelectedId = connectionId;
		Confirming = null;
	}

	void RefreshLogs()
	{
		AdminNet.RequestLogs( LogFilter ?? "" );
	}

	/// <summary>
	/// First click arms the action, a second click within a few seconds runs it.
	/// </summary>
	void Confirm( string action, Action run )
	{
		if ( Confirming == action )
		{
			Confirming = null;
			run();
			return;
		}

		Confirming = action;
		sinceConfirm = 0;
	}

	string ConfirmLabel( string action )
	{
		return Language.GetPhrase( Confirming == action ? "ui.admin.confirm" : $"ui.admin.{action}" );
	}

	void Kick()
	{
		if ( !HasReason )
			return;

		RunOnSelected( "kick", Clean( Reason ) );
		Reason = "";
	}

	void Ban()
	{
		if ( !HasReason )
			return;

		var duration = string.IsNullOrWhiteSpace( Duration ) ? "1d" : Duration.Trim().Replace( " ", "" );
		RunOnSelected( "ban", $"{duration} {Clean( Reason )}" );
		Reason = "";
	}

	void RunOnSelected( string command, string? rest = null )
	{
		var target = Selected;
		if ( target is null )
			return;

		Run( $"/{command} #{target.ConnectionId}{(rest is null ? "" : " " + rest)}" );
	}

	void Run( string line )
	{
		ChatNet.RequestSay( line );
		sinceRefresh = RefreshSeconds - 0.4f;
	}

	/// <summary>
	/// One line, no quotes: the command parser would read them as grouping.
	/// </summary>
	static string Clean( string text ) => text.Replace( '"', '\'' ).Replace( '\n', ' ' ).Trim();

	bool IsSelf( AdminPlayerRow row ) => Connection.Local is { } local && row.ConnectionId == local.Id.ToString();

	string CharacterLabel( AdminPlayerRow row )
	{
		if ( row.CharacterName.Length == 0 )
			return Language.GetPhrase( "ui.admin.in_menu" );

		var faction = row.Faction.StartsWith( '#' ) ? Language.GetPhrase( row.Faction[1..] ) : row.Faction;
		var name = row.DisplayName.Length > 0 ? $"{row.DisplayName} ({row.CharacterName})" : row.CharacterName;
		return faction.Length > 0 ? $"{name} · {faction}" : name;
	}

	void StopPropagation( PanelEvent e )
	{
		e.StopPropagation();
	}

	protected override int BuildHash()
	{
		return HashCode.Combine( IsOpen, Tab, SelectedId, Confirming, Client?.Version ?? -1, HasReason, HighContrast );
	}
}
