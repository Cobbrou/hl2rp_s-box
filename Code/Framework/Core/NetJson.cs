#nullable enable

using System.Text.Json;

namespace Nexus;

/// <summary>
/// JSON used for the payloads of targeted RPCs (snapshots, menus, chat lines). Always passes explicit
/// options: the dedicated server's API whitelist rejects the option-less <c>JsonSerializer</c> overloads
/// (they bind to <c>JsonTypeInfo</c>), although the editor accepts them.
/// </summary>
public static class NetJson
{
	// Read-only once used by System.Text.Json; never modified after construction.
	static readonly JsonSerializerOptions Options = new();

	public static string Serialize<T>( T value ) => JsonSerializer.Serialize( value, Options );

	public static T? Deserialize<T>( string json ) => JsonSerializer.Deserialize<T>( json, Options );
}
