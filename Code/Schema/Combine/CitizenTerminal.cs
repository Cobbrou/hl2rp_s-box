#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.HL2.Identity;
using Nexus.Interaction;

namespace Nexus.HL2.Combine;

/// <summary>
/// World-placed Citizen Terminal (docs/04-mecaniques.md §4.6, docs/07-ui-ux.md §1):
/// allows citizens to inspect their own civic status / loyalty points and serves as a relay point for <c>/request</c>.
/// </summary>
[Title( "Citizen Terminal" ), Category( "Nexus HL2" ), Icon( "contact_mail" )]
public sealed class CitizenTerminal : Component, IInteractable
{
	public const string StatusOptionId = "check_status";
	public const string RequestInfoOptionId = "request_info";

	[Property] public string TerminalId { get; set; } = "citizen_terminal_1";
	[Property] public string DisplayName { get; set; } = "#hl2.terminal.citizen";
	[Property] public float InteractRange { get; set; } = 135f;

	protected override void OnStart()
	{
		if ( GetComponent<Collider>() is null )
		{
			var collider = GameObject.AddComponent<BoxCollider>();
			collider.Scale = new Vector3( 36f, 36f, 60f );
		}
	}

	/// <summary>
	/// True if <paramref name="worldPos"/> is within <paramref name="maxDistance"/> of any citizen terminal on the map.
	/// </summary>
	public static bool IsNearAny( Scene scene, Vector3 worldPos, float maxDistance = 240f )
	{
		foreach ( var terminal in scene.GetAll<CitizenTerminal>() )
		{
			if ( terminal.IsValid() && Vector3.DistanceBetween( worldPos, terminal.WorldPosition ) <= maxDistance )
				return true;
		}
		return false;
	}

	public string GetInteractionTitle()
	{
		if ( string.IsNullOrEmpty( DisplayName ) )
			return Language.GetPhrase( "hl2.terminal.citizen" );

		var translated = DisplayName.StartsWith( '#' ) ? Language.GetPhrase( DisplayName[1..] ) : DisplayName;
		return string.IsNullOrEmpty( translated ) ? DisplayName : translated;
	}

	public float GetInteractionRange() => InteractRange;

	public IEnumerable<InteractionOption> GetInteractionOptions( PlayerContext ctx )
	{
		yield return new InteractionOption
		{
			Id = StatusOptionId,
			LabelKey = "hl2.terminal.check_status",
			Order = 10
		};
		yield return new InteractionOption
		{
			Id = RequestInfoOptionId,
			LabelKey = "hl2.terminal.request_help",
			Order = 20
		};
	}

	public Task<string?> ExecuteInteraction( PlayerContext ctx, string optionId )
	{
		if ( !ctx.HasCharacter )
			return Task.FromResult<string?>( "err.command.no_character" );

		if ( string.Equals( optionId, StatusOptionId, StringComparison.OrdinalIgnoreCase ) )
		{
			var character = ctx.Character!;
			var cid = CidSystem.GetCid( character ) ?? "—";
			var df = DatafileSystem.Current?.Service.GetByCharacter( character.Id );
			var lp = df?.LoyaltyPoints ?? CivilStatusEvaluator.GetLoyaltyPoints( character );
			var status = df?.ComputeStatus() ?? CivilStatusEvaluator.Evaluate( character );
			var statusKey = CivilStatusEvaluator.GetLabelKey( status );
			var statusLabel = statusKey.StartsWith( '#' ) ? Language.GetPhrase( statusKey[1..] ) : statusKey;
			var alertLabel = AlertSystem.Current is { } alert
				? Language.GetPhrase( AlertLevelInfo.LabelKey( alert.Service.CurrentLevel ) )
				: Language.GetPhrase( "hl2.alert.civil_stability" );

			var body = Language.GetPhrase( "hl2.terminal.status_body", new Dictionary<string, object>
			{
				["Cid"] = cid,
				["Name"] = character.Name,
				["Status"] = statusLabel,
				["Lp"] = lp,
				["Alert"] = alertLabel
			} );

			ctx.Server.Interaction?.ShowInspect( ctx.Connection, GetInteractionTitle(), body );
			return Task.FromResult<string?>( null );
		}

		if ( string.Equals( optionId, RequestInfoOptionId, StringComparison.OrdinalIgnoreCase ) )
			return Task.FromResult<string?>( "hl2.terminal.request_usage" );

		return Task.FromResult<string?>( null );
	}
}
