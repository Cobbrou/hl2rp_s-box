#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Interaction;

namespace Nexus.Doors;

/// <summary>
/// A controllable door placed in a map (docs/04-mecaniques.md §6, docs/06-modele-donnees.md §8).
/// Identified by a stable <see cref="DoorId"/> so assignments and lock states survive restarts.
/// Only open/locked/title display state is replicated via <c>[Sync( FromHost )]</c>; access lists remain host-only.
/// </summary>
[Title( "Door" ), Category( "Nexus" ), Icon( "door_front" )]
public sealed class DoorComponent : Component, IInteractable
{
	public const string ToggleOptionId = "toggle";
	public const string LockOptionId = "lock_toggle";
	public const string KnockOptionId = "knock";

	/// <summary>
	/// Stable ID unique within the map (e.g. <c>block_b_apt_12</c>). Never rename once persisted.
	/// </summary>
	[Property] public string DoorId { get; set; } = "";

	/// <summary>
	/// Default localization token or title shown under the crosshair.
	/// </summary>
	[Property] public string DisplayName { get; set; } = "#ui.door.default";

	[Property] public DoorAccessType DefaultAccessType { get; set; } = DoorAccessType.Public;

	/// <summary>
	/// Faction IDs allowed when <see cref="DefaultAccessType"/> is <see cref="DoorAccessType.Faction"/>.
	/// </summary>
	[Property] public List<string> DefaultAllowedFactions { get; set; } = new();

	/// <summary>
	/// Permission nodes that bypass lock/assignment restrictions (e.g. <c>hl2.doors.override</c> for Civil Protection).
	/// </summary>
	[Property] public List<string> DefaultOverridePermissions { get; set; } = new();

	/// <summary>
	/// Optional key group linking multiple doors to a single key item (e.g. <c>block_b_apt_12</c>).
	/// </summary>
	[Property] public string DefaultKeyGroup { get; set; } = "";

	[Property] public bool DefaultLocked { get; set; }

	/// <summary>
	/// Local yaw swing angle in degrees when open (0 = no rotation, e.g. for sliding doors).
	/// </summary>
	[Property] public float OpenAngle { get; set; } = 90f;

	/// <summary>
	/// Optional local translation offset when open (for sliding doors).
	/// </summary>
	[Property] public Vector3 OpenOffset { get; set; } = Vector3.Zero;

	/// <summary>
	/// Smooth interpolation speed between closed and open poses.
	/// </summary>
	[Property] public float OpenSpeed { get; set; } = 6f;

	[Property] public float InteractRange { get; set; } = 130f;

	[Sync( SyncFlags.FromHost )]
	public bool IsOpen { get; set; }

	[Sync( SyncFlags.FromHost )]
	public bool IsLocked { get; set; }

	[Sync( SyncFlags.FromHost )]
	public string SyncedTitle { get; set; } = "";

	Vector3 closedLocalPosition;
	Rotation closedLocalRotation;
	float openProgress;
	bool poseCaptured;

	protected override void OnStart()
	{
		closedLocalPosition = LocalPosition;
		closedLocalRotation = LocalRotation;
		openProgress = IsOpen ? 1f : 0f;
		poseCaptured = true;
		ApplyPose();
	}

	protected override void OnUpdate()
	{
		if ( !poseCaptured )
			return;

		var target = IsOpen ? 1f : 0f;
		if ( MathF.Abs( openProgress - target ) < 0.001f )
			return;

		openProgress = openProgress.LerpTo( target, Math.Clamp( Time.Delta * Math.Max( 1f, OpenSpeed ), 0f, 1f ) );
		if ( MathF.Abs( openProgress - target ) < 0.002f )
			openProgress = target;

		ApplyPose();
	}

	void ApplyPose()
	{
		if ( MathF.Abs( OpenAngle ) > 0.01f )
			LocalRotation = closedLocalRotation * Rotation.FromYaw( OpenAngle * openProgress );

		if ( !OpenOffset.IsNearZeroLength )
			LocalPosition = closedLocalPosition + closedLocalRotation * (OpenOffset * openProgress);
	}

	public string GetDisplayTitle()
	{
		var raw = !string.IsNullOrEmpty( SyncedTitle ) ? SyncedTitle : DisplayName;
		if ( string.IsNullOrEmpty( raw ) )
			raw = "#ui.door.default";

		var translated = raw.StartsWith( '#' ) ? Language.GetPhrase( raw[1..] ) : raw;
		return string.IsNullOrEmpty( translated ) ? raw : translated;
	}

	public string GetInteractionTitle()
	{
		var title = GetDisplayTitle();
		if ( !IsLocked )
			return title;

		var lockedTag = Language.GetPhrase( "ui.door.locked_suffix" );
		return string.IsNullOrEmpty( lockedTag ) ? $"{title} (Locked)" : $"{title} {lockedTag}";
	}

	public float GetInteractionRange() => InteractRange;

	public IEnumerable<InteractionOption> GetInteractionOptions( PlayerContext ctx )
	{
		yield return new InteractionOption
		{
			Id = ToggleOptionId,
			LabelKey = IsOpen ? "ui.door.close" : "ui.door.open",
			Order = 10
		};

		if ( ctx.Server.Doors?.CanControlLock( ctx, this ) == true )
		{
			yield return new InteractionOption
			{
				Id = LockOptionId,
				LabelKey = IsLocked ? "ui.door.unlock" : "ui.door.lock",
				Order = 20
			};
		}

		if ( IsLocked && !IsOpen )
		{
			yield return new InteractionOption
			{
				Id = KnockOptionId,
				LabelKey = "ui.door.knock",
				Order = 30
			};
		}
	}

	public Task<string?> ExecuteInteraction( PlayerContext ctx, string optionId )
	{
		var doors = ctx.Server.Doors;
		if ( doors is null )
			return Task.FromResult<string?>( "err.generic" );

		if ( string.Equals( optionId, ToggleOptionId, StringComparison.OrdinalIgnoreCase ) )
			return Task.FromResult( doors.TryToggleOpen( ctx, this ) );

		if ( string.Equals( optionId, LockOptionId, StringComparison.OrdinalIgnoreCase ) )
			return Task.FromResult( doors.TryToggleLock( ctx, this ) );

		if ( string.Equals( optionId, KnockOptionId, StringComparison.OrdinalIgnoreCase ) )
			return Task.FromResult( doors.TryKnock( ctx, this ) );

		return Task.FromResult<string?>( null );
	}
}
