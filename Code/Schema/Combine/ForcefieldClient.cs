#nullable enable

using System;
using System.Text.Json;

namespace Nexus.HL2.Combine;

/// <summary>
/// Client-side cache of which <see cref="ForcefieldComponent"/> barriers the local player is currently
/// authorized to pass through. Populated strictly by targeted host RPCs.
/// </summary>
public sealed class ForcefieldClient : Component
{
	public static ForcefieldClient? Current => Game.ActiveScene?.Get<ForcefieldClient>();

	readonly HashSet<string> passableIds = new( StringComparer.OrdinalIgnoreCase );

	public bool CanPass( string forcefieldId )
	{
		return !string.IsNullOrEmpty( forcefieldId ) && passableIds.Contains( forcefieldId );
	}

	public void ApplyAccess( string json )
	{
		passableIds.Clear();
		var ids = JsonSerializer.Deserialize<List<string>>( json );
		if ( ids is null )
			return;

		foreach ( var id in ids )
			passableIds.Add( id );
	}
}
