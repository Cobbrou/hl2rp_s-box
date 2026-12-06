#nullable enable

using System.Globalization;

namespace Nexus.Chat;

/// <summary>
/// The chat classes of the framework (docs/04-mecaniques.md §2.1). Registered by <see cref="NexusServer"/>
/// before the schema's. Ranges are world units, about 40 per metre.
/// </summary>
public static class DefaultChatClasses
{
	public const string StaffNode = "nexus.chat.staff";
	public const string EventNode = "nexus.admin.event";
	public const int DefaultDiceSides = 100;
	public const int MaxDiceSides = 1000;

	public static void Register( ChatRegistry registry )
	{
		registry.Register( new ChatClass
		{
			Id = "ic",
			Commands = new[] { "say" },
			IsDefault = true,
			Range = 400f,
			RequiresCharacter = true,
			UsesRecognition = true,
			FormatKey = "chat.format.ic",
			HelpKey = "chat.help.ic"
		} );

		registry.Register( new ChatClass
		{
			Id = "yell",
			Commands = new[] { "y", "yell" },
			Range = 1000f,
			RequiresCharacter = true,
			UsesRecognition = true,
			FormatKey = "chat.format.yell",
			HelpKey = "chat.help.yell",
			Color = "#f0d58c"
		} );

		registry.Register( new ChatClass
		{
			Id = "whisper",
			Commands = new[] { "w", "whisper" },
			Range = 120f,
			RequiresCharacter = true,
			UsesRecognition = true,
			FormatKey = "chat.format.whisper",
			HelpKey = "chat.help.whisper",
			Color = "#a9b4c2"
		} );

		registry.Register( new ChatClass
		{
			Id = "me",
			Commands = new[] { "me" },
			Range = 400f,
			RequiresCharacter = true,
			UsesRecognition = true,
			FormatKey = "chat.format.me",
			HelpKey = "chat.help.me",
			ArgumentsHint = "<action>",
			Color = "#d9b38c"
		} );

		registry.Register( new ChatClass
		{
			Id = "it",
			Commands = new[] { "it" },
			Range = 400f,
			RequiresCharacter = true,
			UsesRecognition = true,
			FormatKey = "chat.format.it",
			HelpKey = "chat.help.it",
			ArgumentsHint = "<description>",
			Color = "#d9b38c"
		} );

		registry.Register( new ChatClass
		{
			Id = "roll",
			Commands = new[] { "roll" },
			Range = 400f,
			RequiresCharacter = true,
			UsesRecognition = true,
			FormatKey = "chat.format.roll",
			HelpKey = "chat.help.roll",
			ArgumentsHint = "[sides]",
			AllowEmptyText = true,
			Color = "#9fc79a",
			Prepare = PrepareRoll
		} );

		registry.Register( new ChatClass
		{
			Id = "ooc",
			Commands = new[] { "ooc" },
			Prefixes = new[] { "//" },
			Scope = ChatScope.Global,
			Channel = ChatChannels.OutOfCharacter,
			FormatKey = "chat.format.ooc",
			HelpKey = "chat.help.ooc",
			CooldownSeconds = 10f,
			Color = "#8fb8de"
		} );

		registry.Register( new ChatClass
		{
			Id = "looc",
			Commands = new[] { "looc" },
			Prefixes = new[] { ".//" },
			Range = 400f,
			RequiresCharacter = true,
			Channel = ChatChannels.OutOfCharacter,
			FormatKey = "chat.format.looc",
			HelpKey = "chat.help.looc",
			Color = "#b3cfe6"
		} );

		registry.Register( new ChatClass
		{
			Id = "pm",
			Commands = new[] { "pm", "msg" },
			Scope = ChatScope.Private,
			Channel = ChatChannels.OutOfCharacter,
			FormatKey = "chat.format.pm_in",
			SenderFormatKey = "chat.format.pm_out",
			HelpKey = "chat.help.pm",
			ArgumentsHint = "<player> <text>",
			Color = "#e0a3d8"
		} );

		registry.Register( new ChatClass
		{
			Id = "staff",
			Commands = new[] { "a", "staff" },
			Scope = ChatScope.Permission,
			Permission = StaffNode,
			ListenPermission = StaffNode,
			Channel = ChatChannels.Staff,
			FormatKey = "chat.format.staff",
			HelpKey = "chat.help.staff",
			Color = "#e6876f"
		} );

		// Staff narration (docs/08-administration.md §3): heard by everyone, signed by nobody. Logged as chat.event.
		registry.Register( new ChatClass
		{
			Id = "event",
			Commands = new[] { "event" },
			Scope = ChatScope.Global,
			Permission = EventNode,
			Channel = ChatChannels.InCharacter,
			FormatKey = "chat.format.event",
			HelpKey = "chat.help.event",
			Color = "#f2c66d"
		} );
	}

	/// <summary>
	/// <c>/roll [sides]</c>: one draw on the host, the same result for every recipient.
	/// </summary>
	static string? PrepareRoll( ChatMessage message )
	{
		var sides = DefaultDiceSides;
		if ( message.Text.Length > 0 && (!int.TryParse( message.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out sides ) || sides < 2 || sides > MaxDiceSides) )
		{
			// Error arguments travel in Args too.
			message.Args["Max"] = MaxDiceSides.ToString( CultureInfo.InvariantCulture );
			return "err.chat.roll_sides";
		}

		message.Args["Result"] = Game.Random.Next( 1, sides + 1 ).ToString( CultureInfo.InvariantCulture );
		message.Args["Max"] = sides.ToString( CultureInfo.InvariantCulture );
		message.Text = "";
		return null;
	}
}
