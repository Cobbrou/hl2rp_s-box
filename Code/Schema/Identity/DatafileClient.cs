#nullable enable

using System.Text.Json;

namespace Nexus.HL2.Identity;

/// <summary>
/// Client-side cache of private Combine datafile responses received strictly via targeted RPC.
/// Never replicated via <c>[Sync]</c>.
/// </summary>
public sealed class DatafileClient : Component
{
	public static DatafileClient? Current => Game.ActiveScene?.Get<DatafileClient>();

	public DatafileSnapshot? ActiveDatafile { get; private set; }
	public List<DatafileSummary> SearchResults { get; private set; } = new();
	public List<DatafileSummary> BolList { get; private set; } = new();
	public int Version { get; private set; }

	public void ApplyDatafile( string json )
	{
		ActiveDatafile = JsonSerializer.Deserialize<DatafileSnapshot>( json );
		Version++;
	}

	public void ApplySearchResults( string json )
	{
		SearchResults = JsonSerializer.Deserialize<List<DatafileSummary>>( json ) ?? new();
		Version++;
	}

	public void ApplyBolList( string json )
	{
		BolList = JsonSerializer.Deserialize<List<DatafileSummary>>( json ) ?? new();
		Version++;
	}

	public void Clear()
	{
		ActiveDatafile = null;
		SearchResults.Clear();
		BolList.Clear();
		Version++;
	}
}
