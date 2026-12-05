#nullable enable

namespace Nexus.Chat;

/// <summary>
/// One message as delivered to one recipient (serialized to JSON in a targeted RPC). Already personalised:
/// the name in <see cref="Args"/> is the one this recipient knows. The client translates <see cref="FormatKey"/>.
/// </summary>
public sealed class ChatLine
{
	public string ClassId { get; set; } = "";
	public string Channel { get; set; } = "";
	public string FormatKey { get; set; } = "";
	public string Color { get; set; } = "";
	public Dictionary<string, string> Args { get; set; } = new();
}
