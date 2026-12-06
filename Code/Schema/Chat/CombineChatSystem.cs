#nullable enable

using System;
using System.Globalization;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Chat;
using Nexus.Commands;
using Nexus.HL2.Combine;
using Nexus.HL2.Identity;
using Nexus.HL2.Items;
using Nexus.Items;

namespace Nexus.HL2.Chat;

/// <summary>
/// Scene system registering Half-Life 2 chat channels (<c>/r</c>, <c>/dispatch</c>, <c>/request</c>, <c>/v</c>),
/// the <see cref="RadioBehavior"/> item behavior and the <c>/freq</c> radio tuning command
/// (docs/04-mecaniques.md §2.2).
/// </summary>
public sealed class CombineChatSystem : GameObjectSystem<CombineChatSystem>, IItemHooks, IChatHooks, ICommandHooks
{
	public const string CpRadioPermission = "hl2.cp.radio";
	public const string DispatchPermission = "hl2.cp.dispatch";
	public const string RequestReceivePermission = "hl2.cp.requests.receive";
	public const string VoicelinePermission = "hl2.cp.voicelines";

	public const string EncryptedCombineFrequency = "combine";
	public const string RadioFreqDataKey = "hl2.radioFreq";
	const float OverhearRadioRange = 260f;

	/// <summary>
	/// Host event fired whenever a citizen submits <c>/request</c>: (senderLabel, message, worldPosition).
	/// Consumed by the CP Visor HUD system.
	/// </summary>
	public event Action<string, string, Vector3>? OnRequestReceived;

	public CombineChatSystem( Scene scene ) : base( scene )
	{
	}

	void IItemHooks.RegisterItemBehaviors( ItemBehaviorRegistry registry )
	{
		registry.Register( new RadioBehavior() );
	}

	void IChatHooks.RegisterChatClasses( ChatRegistry registry )
	{
		// /r <message> — Radio transmission on active frequency (item or integrated CP suit radio).
		registry.Register( new ChatClass
		{
			Id = "hl2.radio",
			Commands = new[] { "r", "radio" },
			Scope = ChatScope.Custom,
			RequiresCharacter = true,
			UsesRecognition = true,
			Channel = ChatChannels.Radio,
			FormatKey = "chat.hl2.radio",
			HelpKey = "chat.help.hl2.radio",
			Color = "#7ad4a2",
			Prepare = PrepareRadio,
			ResolveRecipients = ResolveRadioRecipients,
			OnSent = OnRadioSent
		} );

		// /dispatch <message> — Overwatch city-wide announcement.
		registry.Register( new ChatClass
		{
			Id = "hl2.dispatch",
			Commands = new[] { "dispatch" },
			Scope = ChatScope.Global,
			Permission = DispatchPermission,
			RequiresCharacter = false,
			UsesRecognition = false,
			Channel = ChatChannels.InCharacter,
			FormatKey = "chat.hl2.dispatch",
			HelpKey = "chat.help.hl2.dispatch",
			Color = "#5fd0e8",
			CooldownSeconds = 5f,
			OnSent = ( _, _ ) => CombineAudioNet.Broadcast( CombineAudioNet.DispatchChime )
		} );

		// /request <message> — Citizen request relayed to all online Civil Protection units.
		registry.Register( new ChatClass
		{
			Id = "hl2.request",
			Commands = new[] { "request", "req" },
			Scope = ChatScope.Custom,
			RequiresCharacter = true,
			UsesRecognition = false,
			Channel = ChatChannels.Radio,
			FormatKey = "chat.hl2.request",
			SenderFormatKey = "chat.hl2.request_self",
			HelpKey = "chat.help.hl2.request",
			Color = "#f0c66c",
			CooldownSeconds = 15f,
			Prepare = PrepareRequest,
			ResolveRecipients = ResolveRequestRecipients,
			OnSent = OnRequestSent
		} );

		// /v <code> — Civil Protection filtered voiceline.
		registry.Register( new ChatClass
		{
			Id = "hl2.voiceline",
			Commands = new[] { "v", "voice" },
			Scope = ChatScope.Local,
			Range = 480f,
			Permission = VoicelinePermission,
			RequiresCharacter = true,
			UsesRecognition = true,
			Channel = ChatChannels.InCharacter,
			FormatKey = "chat.hl2.voiceline",
			HelpKey = "chat.help.hl2.voiceline",
			ArgumentsHint = "<code|list>",
			Color = "#88d4f2",
			CooldownSeconds = 2f,
			Prepare = PrepareVoiceline,
			OnSent = ( _, recipients ) => CombineAudioNet.SendToMany( recipients.Select( r => r.Connection ), CombineAudioNet.RadioClick )
		} );
	}

	void ICommandHooks.RegisterCommands( CommandRegistry registry )
	{
		registry.Register( new CommandDefinition
		{
			Name = "freq",
			Aliases = new[] { "frequency", "setfreq" },
			Arguments = new[] { new CommandArgument( "frequency", CommandArgumentType.Word, IsOptional: true ) },
			HelpKey = "cmd.freq.help",
			Handler = ctx =>
			{
				if ( !ctx.Caller.HasCharacter || ctx.Caller.Character is null )
					return CommandResult.Fail( "err.command.no_character" );

				if ( ctx.Caller.Server.IsPawnIncapacitated( ctx.Caller.Connection ) )
					return CommandResult.Fail( "err.pawn.incapacitated" );

				var current = GetActiveFrequency( ctx.Caller );
				if ( !ctx.Has( "frequency" ) )
				{
					if ( current is null )
						return CommandResult.Fail( "err.hl2.no_radio" );

					return CommandResult.Success( "hl2.radio.current_freq", new Dictionary<string, string> { ["Freq"] = FormatFreqDisplay( current ) } );
				}

				var raw = ctx.GetText( "frequency" ).Trim().ToLowerInvariant();
				if ( !TryValidateFrequency( ctx.Caller, raw, out var normalized, out var errorKey ) )
					return CommandResult.Fail( errorKey ?? "err.hl2.bad_frequency" );

				return SetFrequency( ctx.Caller, normalized );
			}
		} );
	}

	string? PrepareRadio( ChatMessage message )
	{
		var freq = GetActiveFrequency( message.Speaker );
		if ( freq is null )
			return "err.hl2.no_radio";

		if ( string.Equals( freq, EncryptedCombineFrequency, StringComparison.OrdinalIgnoreCase )
			&& !message.Speaker.Has( CpRadioPermission ) )
		{
			return "err.hl2.radio_encrypted";
		}

		message.Args["Freq"] = FormatFreqDisplay( freq );
		message.Args["_rawFreq"] = freq;
		return null;
	}

	List<AccountSession> ResolveRadioRecipients( ChatMessage message, IReadOnlyList<AccountSession> online )
	{
		var speaker = message.Speaker.Session;
		var rawFreq = message.Args.GetValueOrDefault( "_rawFreq" ) ?? "";
		var server = message.Speaker.Server;
		var list = new List<AccountSession> { speaker };

		foreach ( var session in online )
		{
			if ( session == speaker )
				continue;

			var ctx = server.Resolve( session.Connection );
			if ( ctx is null || !ctx.HasCharacter )
				continue;

			var listenerFreq = GetActiveFrequency( ctx );
			if ( listenerFreq is not null && string.Equals( listenerFreq, rawFreq, StringComparison.OrdinalIgnoreCase ) )
				list.Add( session );
		}

		return list;
	}

	void OnRadioSent( ChatMessage message, IReadOnlyList<AccountSession> recipients )
	{
		CombineAudioNet.SendToMany( recipients.Select( r => r.Connection ), CombineAudioNet.RadioClick );

		// Nearby bystanders who are NOT on the frequency still overhear the speaker muttering into their radio.
		var server = message.Speaker.Server;
		var speakerPawn = server.Pawns?.Get( message.Speaker.Connection );
		var speakerChar = message.Speaker.Character;
		if ( speakerPawn is null || !speakerPawn.IsValid() || speakerChar is null || server.Accounts is null )
			return;

		var heardRadio = new HashSet<Guid>( recipients.Select( r => r.Connection.Id ) );
		var from = speakerPawn.WorldPosition;

		foreach ( var session in server.Accounts.Sessions )
		{
			if ( !session.Connection.IsActive || heardRadio.Contains( session.Connection.Id ) )
				continue;

			var listenerChar = server.Characters?.GetActive( session.Connection );
			var listenerPawn = server.Pawns?.Get( session.Connection );
			if ( listenerChar is null || listenerPawn is null || !listenerPawn.IsValid() )
				continue;

			if ( Vector3.DistanceBetween( from, listenerPawn.WorldPosition ) > OverhearRadioRange )
				continue;

			var known = server.Recognition?.KnownName( listenerChar, speakerChar )
				?? CharacterValidator.Excerpt( speakerChar.Description, CharacterCommands.StrangerExcerptLength );

			ChatNet.Send( session.Connection, new ChatLine
			{
				ClassId = "hl2.radio.overheard",
				Channel = ChatChannels.InCharacter,
				Color = "#c8c4b8",
				FormatKey = "chat.hl2.radio_overheard",
				Args = new Dictionary<string, string>
				{
					["Name"] = known,
					["Text"] = message.Text
				}
			} );
		}
	}

	string? PrepareRequest( ChatMessage message )
	{
		var server = message.Speaker.Server;
		var pawn = server.Pawns?.Get( message.Speaker.Connection );
		if ( pawn is null || !pawn.IsValid() )
			return "err.command.no_pawn";

		// If the map has citizen terminals placed, require standing near one.
		if ( Scene.GetAll<CitizenTerminal>().Any() && !CitizenTerminal.IsNearAny( Scene, pawn.WorldPosition ) )
			return "err.hl2.request_need_terminal";

		var character = message.Speaker.Character!;
		var cid = CidSystem.GetCid( character );
		var senderLabel = cid is not null ? $"{character.Name} (CID #{cid})" : character.Name;
		message.Args["Name"] = senderLabel;
		return null;
	}

	List<AccountSession> ResolveRequestRecipients( ChatMessage message, IReadOnlyList<AccountSession> online )
	{
		var speaker = message.Speaker.Session;
		var server = message.Speaker.Server;
		var list = new List<AccountSession> { speaker };

		foreach ( var session in online )
		{
			if ( session == speaker )
				continue;

			var ctx = server.Resolve( session.Connection );
			if ( ctx is not null && ctx.HasCharacter && ctx.Has( RequestReceivePermission ) )
				list.Add( session );
		}

		return list;
	}

	void OnRequestSent( ChatMessage message, IReadOnlyList<AccountSession> recipients )
	{
		var cpConnections = recipients
			.Where( r => r != message.Speaker.Session )
			.Select( r => r.Connection );
		CombineAudioNet.SendToMany( cpConnections, CombineAudioNet.RequestBeep );

		var pawn = message.Speaker.Server.Pawns?.Get( message.Speaker.Connection );
		var pos = pawn is not null && pawn.IsValid() ? pawn.WorldPosition : Vector3.Zero;
		var senderLabel = message.Args.GetValueOrDefault( "Name" ) ?? message.Speaker.Character?.Name ?? "?";
		OnRequestReceived?.Invoke( senderLabel, message.Text, pos );
	}

	string? PrepareVoiceline( ChatMessage message )
	{
		var code = message.Text.Trim();
		if ( string.Equals( code, "list", StringComparison.OrdinalIgnoreCase ) )
		{
			message.Args["Codes"] = CombineVoicelines.ListCodes();
			return "hl2.voiceline.list";
		}

		if ( !CombineVoicelines.TryResolve( code, out var phrase ) )
		{
			message.Args["Code"] = code;
			message.Args["Codes"] = CombineVoicelines.ListCodes();
			return "err.hl2.voiceline_unknown";
		}

		message.Text = phrase;
		return null;
	}

	/// <summary>
	/// Return the currently active radio frequency of <paramref name="ctx"/> (from a powered-on <c>hl2.radio</c> item
	/// or integrated Civil Protection suit radio), or null if the player has no active radio.
	/// </summary>
	public static string? GetActiveFrequency( PlayerContext ctx )
	{
		if ( !ctx.HasCharacter || ctx.Character is null )
			return null;

		var radioItem = FindCarriedRadio( ctx );
		if ( radioItem is not null && RadioBehavior.IsPowered( radioItem ) )
			return RadioBehavior.GetFrequency( radioItem );

		if ( ctx.Has( CpRadioPermission ) )
		{
			return ctx.Character.Data.TryGetValue( RadioFreqDataKey, out var stored ) && !string.IsNullOrWhiteSpace( stored )
				? stored
				: EncryptedCombineFrequency;
		}

		return null;
	}

	static ItemInstance? FindCarriedRadio( PlayerContext ctx )
	{
		if ( ctx.Character is null || ctx.Server.Inventory is null || ctx.Server.Items is null )
			return null;

		var items = ctx.Server.Items;
		return ctx.Server.Inventory.FindFirstItem( ctx.Character, instance =>
		{
			var def = items.Get( instance.Definition );
			return def is not null && string.Equals( def.Behavior, RadioBehavior.BehaviorName, StringComparison.OrdinalIgnoreCase );
		} );
	}

	static bool TryValidateFrequency( PlayerContext ctx, string raw, out string normalized, out string? errorKey )
	{
		normalized = "";
		errorKey = null;

		if ( string.Equals( raw, EncryptedCombineFrequency, StringComparison.OrdinalIgnoreCase )
			|| string.Equals( raw, "cp", StringComparison.OrdinalIgnoreCase )
			|| string.Equals( raw, "tac", StringComparison.OrdinalIgnoreCase ) )
		{
			if ( !ctx.Has( CpRadioPermission ) )
			{
				errorKey = "err.hl2.radio_encrypted";
				return false;
			}

			normalized = EncryptedCombineFrequency;
			return true;
		}

		if ( double.TryParse( raw.Replace( ',', '.' ), NumberStyles.Float, CultureInfo.InvariantCulture, out var val )
			&& val >= 100.0 && val <= 999.9 )
		{
			normalized = val.ToString( "0.0", CultureInfo.InvariantCulture );
			return true;
		}

		errorKey = "err.hl2.bad_frequency";
		return false;
	}

	static CommandResult SetFrequency( PlayerContext ctx, string normalized )
	{
		var radioItem = FindCarriedRadio( ctx );
		if ( radioItem is not null )
		{
			radioItem.SetData( RadioBehavior.FrequencyKey, normalized );
			radioItem.SetData( RadioBehavior.PoweredKey, "true" );
			if ( ctx.Character!.InventoryId is { } invId )
				ctx.Server.Inventory?.RefreshPlayer( ctx.Connection );
		}
		else if ( ctx.Has( CpRadioPermission ) )
		{
			ctx.Character!.Data[RadioFreqDataKey] = normalized;
		}
		else
		{
			return CommandResult.Fail( "err.hl2.no_radio" );
		}

		return CommandResult.Success( "hl2.radio.tuned", new Dictionary<string, string> { ["Freq"] = FormatFreqDisplay( normalized ) } );
	}

	public static string FormatFreqDisplay( string raw )
	{
		return string.Equals( raw, EncryptedCombineFrequency, StringComparison.OrdinalIgnoreCase )
			? "COMBINE-TAC"
			: $"{raw} MHz";
	}
}
