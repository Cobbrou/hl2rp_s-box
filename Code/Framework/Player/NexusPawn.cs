#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Characters;
using Nexus.Interaction;
using Nexus.UI;

namespace Nexus.Player;

/// <summary>
/// Network adapter of a player's body. Movement stays owned by the client (ADR 0001 §4); everything
/// else (observer state, teleports) is decided by the host.
/// </summary>
[Title( "Nexus Pawn" ), Category( "Nexus" ), Icon( "person" )]
public sealed class NexusPawn : Component, IInteractable
{
	public const string NoclipTag = "noclip";

	/// <summary>
	/// Staff observer mode: invisible to others, no collisions, free flight.
	/// 🔍 Still replicated to every client: a modified client could reveal observers. Network visibility (P2) would fix it.
	/// </summary>
	[Sync( SyncFlags.FromHost ), Change( nameof( OnObserverChanged ) )]
	public bool IsObserver { get; set; }

	/// <summary>
	/// Model path of the character being played. Public on purpose: everyone sees the body.
	/// </summary>
	[Sync( SyncFlags.FromHost ), Change( nameof( OnCharacterModelChanged ) )]
	public string CharacterModel { get; set; } = "";

	/// <summary>
	/// Physical description of the character. Public on purpose: anyone who looks at the body may read it.
	/// The name is <b>not</b> here: each client only receives the names it knows (<see cref="Characters.RecognitionNet"/>).
	/// </summary>
	[Sync( SyncFlags.FromHost )]
	public string CharacterDescription { get; set; } = "";

	/// <summary>
	/// Definition ID of the currently equipped weapon (empty if none). Public: others can see what you carry.
	/// </summary>
	[Sync( SyncFlags.FromHost )]
	public string EquippedWeaponId { get; set; } = "";

	/// <summary>
	/// True when the equipped weapon is raised and ready to fire; false (lowered) by default (docs/04-mecaniques.md §8).
	/// </summary>
	[Sync( SyncFlags.FromHost )]
	public bool IsWeaponRaised { get; set; }

	/// <summary>
	/// True when physically restrained (handcuffed / zip-tied): cannot sprint, jump, use items or raise weapons.
	/// </summary>
	[Sync( SyncFlags.FromHost )]
	public bool IsRestrained { get; set; }

	/// <summary>
	/// True when knocked unconscious: immobilized and unable to act or speak IC until woken.
	/// </summary>
	[Sync( SyncFlags.FromHost )]
	public bool IsUnconscious { get; set; }

	/// <summary>
	/// Connection ID of the player escorting this restrained pawn, or <see cref="Guid.Empty"/> if not escorted.
	/// </summary>
	[Sync( SyncFlags.FromHost )]
	public Guid EscortedBy { get; set; }

	/// <summary>
	/// Optional voice filter profile applied by <see cref="ProximityVoice"/> (e.g. <c>combine_mask</c>).
	/// </summary>
	[Sync( SyncFlags.FromHost ), Change( nameof( OnVoiceFilterChanged ) )]
	public string VoiceFilter { get; set; } = "";

	/// <summary>
	/// True while the character is dead and waiting to respawn (docs/04-mecaniques.md §1.3). Public on purpose:
	/// everyone sees the body. Each machine shows a local ragdoll (<see cref="PlayerController.CreateRagdoll"/>).
	/// </summary>
	[Sync( SyncFlags.FromHost ), Change( nameof( OnDeadChanged ) )]
	public bool IsDead { get; set; }

	/// <summary>
	/// Restrained, unconscious or dead: cannot act (interact, fire, use items, speak IC…).
	/// </summary>
	public bool IsIncapacitated => IsRestrained || IsUnconscious || IsDead;

	const float RaiseHoldSeconds = 0.35f;
	const float EscortFollowDistance = 68f;
	const float EscortFollowSpeed = 135f;
	float raiseHoldTimer;
	bool raiseToggledThisHold;
	float defaultWalkSpeed = 110f;
	float defaultRunSpeed = 240f;
	float defaultJumpSpeed = 300f;
	bool speedsCaptured;
	GameObject? ragdoll;

	/// <summary>
	/// Where the eyes are, on every machine (the host and other clients included).
	/// </summary>
	public Vector3 EyePosition => GetComponent<PlayerController>() is { } controller ? controller.EyePosition : WorldPosition + Vector3.Up * 64f;

	/// <summary>
	/// Where the eyes look, as last replicated to this machine.
	/// </summary>
	public Rotation EyeRotation => GetComponent<PlayerController>() is { } controller ? controller.EyeAngles.ToRotation() : WorldRotation;

	/// <summary>
	/// Horizontal look direction, as last replicated to this machine.
	/// </summary>
	public float FacingYaw => GetComponent<PlayerController>() is { } controller ? controller.EyeAngles.yaw : WorldRotation.Yaw();

	protected override void OnStart()
	{
		if ( GetComponent<PlayerController>() is { } controller )
		{
			defaultWalkSpeed = controller.WalkSpeed;
			defaultRunSpeed = controller.RunSpeed;
			defaultJumpSpeed = controller.JumpSpeed;
			speedsCaptured = true;
		}

		ApplyObserver();
		ApplyModel();
		ApplyVoiceFilter();
		ApplyDeath();
	}

	protected override void OnDestroy()
	{
		DestroyRagdoll();
	}

	protected override void OnUpdate()
	{
		ApplyBodyPose();

		if ( IsProxy )
			return;

		ApplyMovementConstraints();
		UpdateWeaponInput();
	}

	void ApplyBodyPose()
	{
		var renderer = GetComponent<PlayerController>()?.Renderer;
		if ( !renderer.IsValid() )
			return;

		var holdType = (IsRestrained || IsUnconscious) ? 0 : ResolveHoldType();
		var lowered = !string.IsNullOrEmpty( EquippedWeaponId ) && !IsWeaponRaised;

		// AnimGraph2 parameters (S&Box 26.12.01: CitizenAnimationHelper and SkinnedModelRenderer.Set are obsolete).
		var parameters = renderer.Animation.Parameters;
		parameters.TrySet( "holdtype", holdType );
		parameters.TrySet( "b_weapon_lower", lowered );
		parameters.TrySet( "sit", IsUnconscious ? 1 : 0 );
		parameters.TrySet( "b_ducked", IsUnconscious );
	}

	void ApplyMovementConstraints()
	{
		var controller = GetComponent<PlayerController>();
		if ( controller is null || !speedsCaptured )
			return;

		if ( IsObserver )
		{
			controller.UseInputControls = true;
			controller.WalkSpeed = defaultWalkSpeed;
			controller.RunSpeed = defaultRunSpeed;
			controller.JumpSpeed = defaultJumpSpeed;
			return;
		}

		if ( IsUnconscious || IsDead )
		{
			controller.UseInputControls = false;
			controller.WishVelocity = Vector3.Zero;
			controller.RunSpeed = 0f;
			controller.WalkSpeed = 0f;
			controller.JumpSpeed = 0f;
			return;
		}

		if ( IsRestrained )
		{
			controller.WalkSpeed = defaultWalkSpeed;
			controller.RunSpeed = defaultWalkSpeed;
			controller.JumpSpeed = 0f;

			if ( EscortedBy != Guid.Empty )
			{
				var escorter = Scene.GetAll<NexusPawn>().FirstOrDefault( p => p.Network.OwnerId == EscortedBy );
				if ( escorter is not null && escorter.IsValid() )
				{
					var desired = escorter.WorldPosition - escorter.EyeRotation.Forward.WithZ( 0f ).Normal * EscortFollowDistance;
					var delta = (desired - WorldPosition).WithZ( 0f );
					var dist = delta.Length;
					controller.UseInputControls = false;
					controller.WishVelocity = dist > 16f
						? delta.Normal * MathF.Min( EscortFollowSpeed, dist * 3f )
						: Vector3.Zero;
					return;
				}
			}

			controller.UseInputControls = true;
			return;
		}

		controller.UseInputControls = true;
		controller.WalkSpeed = defaultWalkSpeed;
		controller.RunSpeed = defaultRunSpeed;
		controller.JumpSpeed = defaultJumpSpeed;
	}

	void OnVoiceFilterChanged( string oldValue, string newValue )
	{
		ApplyVoiceFilter();
	}

	void ApplyVoiceFilter()
	{
		GetComponent<ProximityVoice>()?.ApplyVoiceFilter( VoiceFilter );
	}

	int ResolveHoldType()
	{
		if ( string.IsNullOrEmpty( EquippedWeaponId ) )
			return 0;

		var def = NexusServer.Current?.Items?.Get( EquippedWeaponId );
		var kind = def?.GetParam( "holdType" )?.ToLowerInvariant();
		return kind switch
		{
			"pistol" => 1,
			"rifle" => 2,
			"shotgun" => 3,
			"item" => 4,
			"melee" => 6,
			_ => 1
		};
	}

	void UpdateWeaponInput()
	{
		if ( IsObserver || IsIncapacitated || Chatbox.IsAnyOpen || InventoryPanel.IsAnyOpen || InteractionMenu.IsAnyOpen || VendorPanel.IsAnyOpen )
		{
			raiseHoldTimer = 0f;
			raiseToggledThisHold = false;
			return;
		}

		// Hold B for a short delay to raise or lower the equipped weapon (docs/07-ui-ux.md §3).
		if ( Input.Down( "ToggleRaise" ) )
		{
			if ( !raiseToggledThisHold )
			{
				raiseHoldTimer += Time.Delta;
				if ( raiseHoldTimer >= RaiseHoldSeconds )
				{
					raiseToggledThisHold = true;
					WeaponNet.RequestToggleRaise();
				}
			}
		}
		else
		{
			raiseHoldTimer = 0f;
			raiseToggledThisHold = false;
		}

		// Firing is only allowed when a weapon is equipped AND raised.
		if ( !string.IsNullOrEmpty( EquippedWeaponId ) && IsWeaponRaised && Input.Pressed( "Attack1" ) )
		{
			WeaponNet.RequestFire();
		}
	}

	/// <summary>
	/// Trigger the attack animation on every machine when the host validates a shot/swing.
	/// </summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void PlayAttackAnimation()
	{
		var renderer = GetComponent<PlayerController>()?.Renderer;
		if ( renderer.IsValid() )
			renderer.Animation.Parameters.TryTrigger( "b_attack" );
	}

	void OnCharacterModelChanged( string oldValue, string newValue )
	{
		ApplyModel();
	}

	void ApplyModel()
	{
		if ( string.IsNullOrEmpty( CharacterModel ) )
			return;

		var renderer = GetComponent<PlayerController>()?.Renderer;
		if ( renderer.IsValid() )
			renderer.Model = Model.Load( CharacterModel );
	}

	void OnObserverChanged( bool oldValue, bool newValue )
	{
		ApplyObserver();
	}

	void OnDeadChanged( bool oldValue, bool newValue )
	{
		ApplyDeath();
	}

	/// <summary>
	/// On every machine: swap the body for a local, non-networked ragdoll while dead, and back on respawn.
	/// Ragdolls may settle slightly differently on each client; the pawn (host position) stays the reference.
	/// </summary>
	void ApplyDeath()
	{
		if ( IsDead && !ragdoll.IsValid() && !Application.IsDedicatedServer )
		{
			var controller = GetComponent<PlayerController>();
			if ( controller is not null && controller.Renderer.IsValid() && controller.Renderer.Model is not null )
			{
				ragdoll = controller.CreateRagdoll( $"Ragdoll - {GameObject.Name}" );
				if ( ragdoll.IsValid() )
					ragdoll.NetworkMode = NetworkMode.Never;
			}
		}
		else if ( !IsDead )
		{
			DestroyRagdoll();
		}

		ApplyRendererVisibility();
	}

	void DestroyRagdoll()
	{
		if ( ragdoll.IsValid() )
			ragdoll.Destroy();
		ragdoll = null;
	}

	void ApplyRendererVisibility()
	{
		// Observers stay visible to themselves only; the dead body is drawn by the ragdoll instead.
		var visible = (!IsObserver || !IsProxy) && !IsDead;
		foreach ( var renderer in GetComponentsInChildren<ModelRenderer>( true ) )
		{
			renderer.Enabled = visible;
		}
	}

	void ApplyObserver()
	{
		// On every machine: nobody should bump into, or see, an observer.
		GameObject.Tags.Set( NoclipTag, IsObserver );

		ApplyRendererVisibility();

		// Movement runs on the owner only.
		if ( !IsProxy && GetComponent<ObserverMoveMode>( true ) is { } observerMode )
		{
			observerMode.Enabled = IsObserver;
		}
	}

	/// <summary>
	/// Move the pawn. Runs on the owner, who simulates movement; only the host may call it.
	/// </summary>
	[Rpc.Owner( NetFlags.HostOnly | NetFlags.Reliable )]
	public void TeleportTo( Vector3 position, Angles facing )
	{
		WorldPosition = position;
		Transform.ClearInterpolation();

		if ( GetComponent<PlayerController>() is { } controller )
		{
			controller.EyeAngles = facing;
			if ( controller.Body.IsValid() )
				controller.Body.Velocity = Vector3.Zero;
		}
	}

	public string GetInteractionTitle() => CharacterValidator.Excerpt( CharacterDescription, 48 );

	public IEnumerable<InteractionOption> GetInteractionOptions( PlayerContext ctx )
	{
		yield return new InteractionOption
		{
			Id = "examine",
			LabelKey = "ui.interact.examine_person",
			Order = 10
		};
		yield return new InteractionOption
		{
			Id = "introduce",
			LabelKey = "ui.interact.introduce",
			Order = 20
		};
	}

	public Task<string?> ExecuteInteraction( PlayerContext ctx, string optionId )
	{
		var targetConn = GameObject.Network.Owner;
		var targetChar = targetConn is not null ? ctx.Server.Characters?.GetActive( targetConn ) : null;
		if ( targetConn is null || targetChar is null || ctx.Character is null )
			return Task.FromResult<string?>( null );

		if ( string.Equals( optionId, "examine", StringComparison.OrdinalIgnoreCase ) )
		{
			var title = ctx.Server.Recognition?.KnownName( ctx.Character, targetChar )
				?? CharacterValidator.Excerpt( targetChar.Description, 48 );
			ctx.Server.Interaction?.ShowInspect( ctx.Connection, title, targetChar.Description );
			return Task.FromResult<string?>( null );
		}

		if ( string.Equals( optionId, "introduce", StringComparison.OrdinalIgnoreCase ) )
		{
			var displayName = ctx.Server.Characters?.DisplayName( ctx.Character ) ?? ctx.Character.Name;
			ctx.Server.Recognition?.Introduce( ctx.Character, targetChar, targetConn.Id, displayName );
			ctx.Server.Notify( targetConn, "ui.recognition.introduced", new Dictionary<string, string> { ["Name"] = displayName } );
			ctx.Notify( "cmd.introduce.done", new Dictionary<string, string>
			{
				["Name"] = displayName,
				["Target"] = CharacterValidator.Excerpt( targetChar.Description, 48 )
			} );
			return Task.FromResult<string?>( null );
		}

		return Task.FromResult<string?>( null );
	}
}
