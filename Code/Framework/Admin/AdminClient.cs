#nullable enable

using System.Text.Json;

namespace Nexus.Admin;

/// <summary>
/// Client-side state of the admin panel. Filled only by targeted RPC from <see cref="AdminNet"/>, so it stays
/// empty for anyone the host did not accept as staff.
/// </summary>
[Title( "Admin Client" ), Category( "Nexus" ), Icon( "admin_panel_settings" )]
public sealed class AdminClient : Component
{
	public static AdminClient? Current => Game.ActiveScene?.Get<AdminClient>();

	public AdminPanelSnapshot? Snapshot { get; private set; }
	public List<AdminLogLine> Logs { get; private set; } = new();

	/// <summary>
	/// Bumped on every change, for UI rebuild hashes.
	/// </summary>
	public int Version { get; private set; }

	/// <summary>
	/// Set when the host asks the panel to open (<c>/logs</c>), or when a first snapshot arrives after <c>F4</c>.
	/// The panel consumes it with <see cref="TakeOpenRequest"/>.
	/// </summary>
	(string Tab, string Filter)? openRequest;

	public (string Tab, string Filter)? TakeOpenRequest()
	{
		var request = openRequest;
		openRequest = null;
		return request;
	}

	/// <summary>
	/// The panel asked for a snapshot to open: the first answer opens it on the players tab.
	/// </summary>
	public bool AwaitingOpen { get; set; }

	internal void ApplySnapshot( string json )
	{
		try
		{
			Snapshot = JsonSerializer.Deserialize<AdminPanelSnapshot>( json );
			Version++;
		}
		catch ( JsonException e )
		{
			Log.Warning( $"[Nexus] Bad admin snapshot from host: {e.Message}" );
			return;
		}

		if ( AwaitingOpen )
		{
			AwaitingOpen = false;
			openRequest = ("players", "");
		}
	}

	internal void ApplyLogs( string json )
	{
		try
		{
			Logs = JsonSerializer.Deserialize<List<AdminLogLine>>( json ) ?? new();
			Version++;
		}
		catch ( JsonException e )
		{
			Log.Warning( $"[Nexus] Bad admin logs from host: {e.Message}" );
		}
	}

	internal void ApplyOpen( string tab, string filter )
	{
		openRequest = (tab, filter);
		Version++;
	}
}
