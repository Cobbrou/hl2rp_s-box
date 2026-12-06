#nullable enable

using System.Text.Json;

namespace Nexus.Economy;

/// <summary>
/// Client-side state of the vendor currently open for this player. Updated only by targeted RPC from <see cref="VendorNet"/>.
/// </summary>
[Title( "Vendor Client" ), Category( "Nexus" ), Icon( "store" )]
public sealed class VendorClient : Component
{
	public static VendorClient? Current => Game.ActiveScene?.Get<VendorClient>();

	public VendorSnapshot? ActiveVendor { get; private set; }
	public int Version { get; private set; }

	internal void ApplySnapshot( string json )
	{
		try
		{
			ActiveVendor = JsonSerializer.Deserialize<VendorSnapshot>( json );
			Version++;
		}
		catch ( JsonException e )
		{
			Log.Warning( $"[Nexus] Bad vendor snapshot from host: {e.Message}" );
		}
	}

	internal void ApplyClose()
	{
		if ( ActiveVendor is null )
			return;

		ActiveVendor = null;
		Version++;
	}
}
