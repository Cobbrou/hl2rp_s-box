#nullable enable

using System;
using Nexus.Characters;

namespace Nexus.UI;

/// <summary>
/// Anti-metagaming OOC scoreboard (docs/07-ui-ux.md §1): displays Steam DisplayName and ping only while
/// holding <c>Tab</c> (<c>Score</c>). Never reveals RP character names, factions or ranks.
/// </summary>
[Title( "Scoreboard" ), Category( "Nexus" ), Icon( "leaderboard" )]
public sealed partial class Scoreboard
{
	public sealed class ScoreRow
	{
		public string Name { get; set; } = "";
		public int PingMs { get; set; }
		public bool IsLocal { get; set; }
		public bool IsHost { get; set; }
		public string PingClass { get; set; } = "good";
		public string PingQualityKey { get; set; } = "ui.scoreboard.ping_good";
	}

	const float RefreshInterval = 0.4f;

	bool Visible { get; set; }
	List<ScoreRow> Rows { get; } = new();
	TimeSince sinceRefresh;
	int refreshTick;

	bool HighContrast => UiPreferences.Current?.HighContrast ?? false;

	protected override void OnUpdate()
	{
		var canShow = CharacterClient.Current is { InMenu: false }
			&& !Chatbox.IsAnyOpen
			&& !InventoryPanel.IsAnyOpen
			&& !VendorPanel.IsAnyOpen
			&& !InteractionMenu.IsAnyOpen;

		var wantOpen = canShow && Input.Down( "Score" );
		if ( wantOpen != Visible )
		{
			Visible = wantOpen;
			if ( Visible )
			{
				RebuildRows();
				sinceRefresh = 0;
			}
			return;
		}

		if ( Visible && sinceRefresh >= RefreshInterval )
		{
			sinceRefresh = 0;
			RebuildRows();
		}
	}

	void RebuildRows()
	{
		Rows.Clear();
		var local = Connection.Local;

		foreach ( var conn in Connection.All )
		{
			if ( conn is null || !conn.IsActive )
				continue;

			var ping = Math.Max( 0, (int)MathF.Round( conn.Ping ) );
			var (pingClass, pingKey) = ping switch
			{
				<= 70 => ("good", "ui.scoreboard.ping_good"),
				<= 140 => ("fair", "ui.scoreboard.ping_fair"),
				_ => ("poor", "ui.scoreboard.ping_poor")
			};

			Rows.Add( new ScoreRow
			{
				Name = string.IsNullOrWhiteSpace( conn.DisplayName ) ? conn.Name : conn.DisplayName,
				PingMs = ping,
				IsLocal = local is not null && conn.Id == local.Id,
				IsHost = conn.IsHost,
				PingClass = pingClass,
				PingQualityKey = pingKey
			} );
		}

		Rows.Sort( ( a, b ) => string.Compare( a.Name, b.Name, StringComparison.OrdinalIgnoreCase ) );
		refreshTick++;
	}

	static string Translate( string key )
	{
		var phrase = Language.GetPhrase( key );
		return string.IsNullOrEmpty( phrase ) ? key : phrase;
	}

	protected override int BuildHash()
	{
		return HashCode.Combine( Visible, refreshTick, HighContrast );
	}
}
