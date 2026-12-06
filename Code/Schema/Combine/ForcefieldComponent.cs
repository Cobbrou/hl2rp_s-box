#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Interaction;

namespace Nexus.HL2.Combine;

public enum ForcefieldMode
{
	AuthorizedOnly = 0,
	CombineOnly = 1,
	Disabled = 2
}

/// <summary>
/// Combine energy barrier (docs/04-mecaniques.md §4.6): lets authorized players walk through smoothly while
/// physically blocking unauthorized players. Per-client collision toggle is driven by targeted host RPC
/// (<see cref="ForcefieldNet"/>) backed by host-side boundary enforcement in <see cref="CombineSecuritySystem"/>.
/// </summary>
[Title( "Combine Forcefield" ), Category( "Nexus HL2" ), Icon( "fence" )]
public sealed class ForcefieldComponent : Component, IInteractable
{
	public const string TogglePermission = "hl2.cp.forcefield.toggle";
	public const string AdminPermission = "nexus.admin.doors";

	public const string ModeAuthorizedOption = "mode_authorized";
	public const string ModeCombineOption = "mode_combine";
	public const string ModeDisableOption = "mode_disable";
	public const string InspectOption = "inspect";

	[Property] public string ForcefieldId { get; set; } = "forcefield_1";
	[Property] public string DisplayName { get; set; } = "#hl2.forcefield.name";
	[Property] public ForcefieldMode DefaultMode { get; set; } = ForcefieldMode.AuthorizedOnly;
	[Property] public bool AllowValidCidInAuthorizedMode { get; set; } = true;
	[Property] public List<string> AllowedFactions { get; set; } = new() { "hl2.cp" };
	[Property] public Vector3 BarrierSize { get; set; } = new( 16f, 128f, 112f );
	[Property] public float InteractRange { get; set; } = 150f;
	[Property] public ModelRenderer? FieldRenderer { get; set; }

	[Sync( SyncFlags.FromHost )]
	public int SyncedMode { get; set; }

	BoxCollider? barrierCollider;

	public ForcefieldMode Mode
	{
		get => Enum.IsDefined( typeof( ForcefieldMode ), SyncedMode ) ? (ForcefieldMode)SyncedMode : ForcefieldMode.AuthorizedOnly;
		set => SyncedMode = (int)value;
	}

	protected override void OnStart()
	{
		if ( Networking.IsHost )
			Mode = DefaultMode;

		barrierCollider = GetComponent<BoxCollider>();
		if ( barrierCollider is null )
		{
			barrierCollider = GameObject.AddComponent<BoxCollider>();
			barrierCollider.Scale = BarrierSize;
		}

		if ( FieldRenderer is null )
			FieldRenderer = GetComponent<ModelRenderer>();
	}

	protected override void OnUpdate()
	{
		ApplyVisualsAndLocalCollision();
	}

	void ApplyVisualsAndLocalCollision()
	{
		var mode = Mode;
		if ( FieldRenderer.IsValid() )
		{
			FieldRenderer.Tint = mode switch
			{
				ForcefieldMode.CombineOnly => new Color( 0.92f, 0.34f, 0.24f, 0.55f ),
				ForcefieldMode.Disabled => new Color( 0.22f, 0.26f, 0.30f, 0.12f ),
				_ => new Color( 0.18f, 0.76f, 0.95f, 0.45f )
			};
		}

		if ( barrierCollider is null || !barrierCollider.IsValid() )
			return;

		// On dedicated servers keep collider disabled for player walk-through (host validates position explicitly).
		if ( Application.IsDedicatedServer )
		{
			barrierCollider.Enabled = false;
			return;
		}

		var canLocalPass = mode == ForcefieldMode.Disabled
			|| (ForcefieldClient.Current?.CanPass( ForcefieldId ) ?? false);
		barrierCollider.Enabled = !canLocalPass;
	}

	public string GetInteractionTitle()
	{
		var baseTitle = string.IsNullOrEmpty( DisplayName )
			? Language.GetPhrase( "hl2.forcefield.name" )
			: DisplayName.StartsWith( '#' ) ? Language.GetPhrase( DisplayName[1..] ) : DisplayName;

		var modeKey = Mode switch
		{
			ForcefieldMode.CombineOnly => "hl2.forcefield.mode_combine",
			ForcefieldMode.Disabled => "hl2.forcefield.mode_disabled",
			_ => "hl2.forcefield.mode_authorized"
		};
		var modeLabel = Language.GetPhrase( modeKey );
		return $"{baseTitle} [{modeLabel}]";
	}

	public float GetInteractionRange() => InteractRange;

	public IEnumerable<InteractionOption> GetInteractionOptions( PlayerContext ctx )
	{
		if ( ctx.Has( TogglePermission ) || ctx.Has( AdminPermission ) )
		{
			if ( Mode != ForcefieldMode.AuthorizedOnly )
			{
				yield return new InteractionOption
				{
					Id = ModeAuthorizedOption,
					LabelKey = "hl2.forcefield.set_authorized",
					ProgressLabelKey = "hl2.forcefield.reconfiguring",
					DurationSeconds = 1.5f,
					Order = 10
				};
			}

			if ( Mode != ForcefieldMode.CombineOnly )
			{
				yield return new InteractionOption
				{
					Id = ModeCombineOption,
					LabelKey = "hl2.forcefield.set_combine",
					ProgressLabelKey = "hl2.forcefield.reconfiguring",
					DurationSeconds = 1.5f,
					Order = 20
				};
			}

			if ( Mode != ForcefieldMode.Disabled )
			{
				yield return new InteractionOption
				{
					Id = ModeDisableOption,
					LabelKey = "hl2.forcefield.set_disabled",
					ProgressLabelKey = "hl2.forcefield.reconfiguring",
					DurationSeconds = 1.5f,
					Order = 30
				};
			}
		}
		else
		{
			yield return new InteractionOption
			{
				Id = InspectOption,
				LabelKey = "hl2.forcefield.check_pass",
				Order = 10
			};
		}
	}

	public async Task<string?> ExecuteInteraction( PlayerContext ctx, string optionId )
	{
		if ( CombineSecuritySystem.Current is not { } sec )
			return "err.generic";

		if ( string.Equals( optionId, InspectOption, StringComparison.OrdinalIgnoreCase ) )
		{
			return sec.CanPassForcefield( ctx, this )
				? "hl2.forcefield.pass_granted"
				: "err.hl2.forcefield.pass_denied";
		}

		if ( !ctx.Has( TogglePermission ) && !ctx.Has( AdminPermission ) )
			return "err.command.no_permission";

		var targetMode = optionId switch
		{
			ModeAuthorizedOption => ForcefieldMode.AuthorizedOnly,
			ModeCombineOption => ForcefieldMode.CombineOnly,
			ModeDisableOption => ForcefieldMode.Disabled,
			_ => Mode
		};

		return await sec.TrySetForcefieldMode( ctx, this, targetMode );
	}
}
