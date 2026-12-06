#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Characters;
using Nexus.Inventory;
using Nexus.Items;
using Nexus.Items.Behaviors;
using Nexus.UI;

namespace Nexus.Player;

/// <summary>
/// Weapon presentation and input of a pawn (docs/04-mecaniques.md §8). On every machine: the weapon model in the
/// right hand and the effects the host broadcasts (shots, impacts, reloads). On the owner: the keys (hold B to raise,
/// attack, shove, reload), the first-person view model and the immediate feedback of a shot. Nothing here decides an
/// outcome: <see cref="WeaponService"/> does, on the host.
/// </summary>
[Title( "Pawn Weapon" ), Category( "Nexus" ), Icon( "sports_martial_arts" )]
public sealed class PawnWeapon : Component, ICameraModifier
{
	const float RaiseHoldSeconds = 0.35f;
	const float DryFireDelay = 0.35f;
	const string HoldBone = "hold_r";
	const string FleshSurface = "flesh";
	const string DefaultSurface = "surfaces/default.surface";

	NexusPawn? pawn;
	PlayerController? controller;

	string appliedWeaponId = "";
	WeaponStats? stats;
	GameObject? worldModel;
	WeaponViewModel? viewModel;
	bool lastRaised;
	int reloadToken;

	float raiseHoldTimer;
	bool raiseToggledThisHold;
	RealTimeUntil nextLocalFire;
	RealTimeUntil nextLocalShove;
	RealTimeUntil localReloadEnds;
	int lastSnapshotAmmo = -1;
	int predictedShots;

	float lowerBlend = 1f;
	float bobTime;
	float bobAmount;
	Vector2 sway;
	Angles lastEyeAngles;
	bool hasLastEyeAngles;
	Angles punch;
	float thrust;

	/// <summary>
	/// True while the local player's weapon is reloading (owner only).
	/// </summary>
	public bool IsReloading => !IsProxy && localReloadEnds > 0f;

	/// <summary>
	/// Asks the view model to lower even with the weapon raised (e.g. while sprinting). Owner only.
	/// </summary>
	public bool LowerRequested { get; set; }

	protected override void OnStart()
	{
		pawn = GetComponent<NexusPawn>();
		controller = GetComponent<PlayerController>();
	}

	protected override void OnDestroy()
	{
		DestroyModels();
	}

	protected override void OnUpdate()
	{
		if ( pawn is null || controller is null || Application.IsDedicatedServer )
			return;

		SyncEquippedWeapon();
		UpdateWorldModel();
		UpdateRaiseSound();

		if ( IsProxy )
			return;

		UpdateInput();
		UpdateViewModelMotion();
	}

	void SyncEquippedWeapon()
	{
		var id = pawn!.IsDead ? "" : pawn.EquippedWeaponId ?? "";
		if ( id == appliedWeaponId )
			return;

		appliedWeaponId = id;
		DestroyModels();
		reloadToken++;
		localReloadEnds = 0f;
		predictedShots = 0;
		lastSnapshotAmmo = -1;
		lastRaised = pawn.IsWeaponRaised;
		lowerBlend = 1f;

		var definition = string.IsNullOrEmpty( id ) ? null : NexusServer.Current?.Items?.Get( id );
		stats = definition is null ? null : WeaponStats.From( definition );
		if ( stats is null )
			return;

		CreateWorldModel();

		if ( !IsProxy && !string.IsNullOrEmpty( stats.ViewModel ) )
			viewModel = new WeaponViewModel( Scene, stats );
	}

	void CreateWorldModel()
	{
		var body = controller?.Renderer;
		if ( stats is null || string.IsNullOrEmpty( stats.WorldModel ) || !body.IsValid() )
			return;

		worldModel = Scene.CreateObject( true );
		worldModel.Name = "Weapon World Model";
		worldModel.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		worldModel.NetworkMode = NetworkMode.Never;
		// Under the body, so the engine hides it in first person (and keeps its shadow) like the rest of the body.
		worldModel.SetParent( body.GameObject, false );
		worldModel.LocalTransform = global::Transform.Zero;

		var renderer = worldModel.AddComponent<SkinnedModelRenderer>();
		renderer.Model = Model.Load( stats.WorldModel );
		renderer.Tint = stats.ModelTint;
		renderer.CreateBoneObjects = false;
		if ( stats.WorldBodyGroups is { } groups )
			renderer.BodyGroups = groups;
		FollowHand();
	}

	protected override void OnPreRender()
	{
		// After this frame's animation: glue the weapon to the right hand.
		FollowHand();
	}

	void FollowHand()
	{
		var body = controller?.Renderer;
		if ( !worldModel.IsValid() || !body.IsValid() )
			return;

		if ( body.TryGetBoneTransform( HoldBone, out var hand ) )
			worldModel.WorldTransform = hand.WithScale( 1f );
	}

	void UpdateWorldModel()
	{
		// The body model can be swapped (character model change), taking the hand bone and our model with it.
		if ( !worldModel.IsValid() && stats is not null && !string.IsNullOrEmpty( stats.WorldModel ) && !pawn!.IsDead )
			CreateWorldModel();

		if ( !worldModel.IsValid() )
			return;

		// Same rule as the body: observers are seen by themselves only, the dead are drawn by their ragdoll.
		var visible = !pawn!.IsDead && (!pawn.IsObserver || !IsProxy);
		if ( worldModel.Enabled != visible )
			worldModel.Enabled = visible;
	}

	void UpdateRaiseSound()
	{
		if ( pawn!.IsWeaponRaised == lastRaised )
			return;

		lastRaised = pawn.IsWeaponRaised;
		if ( lastRaised && stats is not null )
			PlaySound( stats.RaiseSound, pawn.EyePosition );
	}

	void DestroyModels()
	{
		if ( worldModel.IsValid() )
			worldModel.Destroy();
		worldModel = null;

		viewModel?.Destroy();
		viewModel = null;
	}

	bool InputBlocked()
	{
		return pawn!.IsObserver || pawn.IsIncapacitated || CharacterClient.Current is not { InMenu: false }
			|| Chatbox.IsAnyOpen || InventoryPanel.IsAnyOpen || InteractionMenu.IsAnyOpen || VendorPanel.IsAnyOpen
			|| AdminPanel.IsAnyOpen || Mouse.Active;
	}

	void UpdateInput()
	{
		if ( InputBlocked() )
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

		if ( stats is null || string.IsNullOrEmpty( pawn!.EquippedWeaponId ) )
			return;

		// Reloading works with the weapon lowered too.
		if ( Input.Pressed( "Reload" ) && !stats.IsMelee && !IsReloading && LocalAmmo() < stats.ClipSize )
			WeaponNet.RequestReload();

		// Attacks only with the weapon raised (docs/04-mecaniques.md §8).
		if ( !pawn.IsWeaponRaised )
			return;

		if ( Input.Pressed( "Attack1" ) && nextLocalFire <= 0f && !IsReloading )
		{
			if ( !stats.IsMelee && LocalAmmo() <= 0 )
			{
				nextLocalFire = DryFireDelay;
				viewModel?.Trigger( "b_attack_dry" );
				PlaySound( stats.DryFireSound, pawn.EyePosition );
			}
			else
			{
				nextLocalFire = stats.FireInterval;
				PredictAttack();
				WeaponNet.RequestFire();
			}
		}

		if ( stats.CanShove && Input.Pressed( "Attack2" ) && nextLocalShove <= 0f )
		{
			nextLocalShove = stats.ShoveInterval;
			thrust = 1f;
			PlaySound( stats.FireSound, pawn.EyePosition );
			WeaponNet.RequestShove();
		}
	}

	/// <summary>
	/// Rounds left in the equipped weapon as this client sees it: the last inventory snapshot minus the shots fired
	/// since (the host has not answered them yet).
	/// </summary>
	int LocalAmmo()
	{
		if ( stats is null || stats.IsMelee )
			return 0;

		var equipped = InventoryClient.Current?.Primary?.Items.FirstOrDefault( i => i.GetBool( WeaponBehavior.EquippedKey ) );
		if ( equipped is null )
			return stats.ClipSize; // Unknown here: let the host decide.

		var snapshot = equipped.GetInt( WeaponBehavior.AmmoKey );
		if ( snapshot != lastSnapshotAmmo )
		{
			lastSnapshotAmmo = snapshot;
			predictedShots = 0;
		}

		return Math.Max( 0, snapshot - predictedShots );
	}

	/// <summary>
	/// Immediate feedback for the shooter, before the host answers: animation, sound, recoil. Impacts wait for the host.
	/// </summary>
	void PredictAttack()
	{
		if ( stats is null )
			return;

		if ( stats.IsMelee )
		{
			viewModel?.Set( "b_attack_has_hit", LocalMeleeTraceHits() );
			punch += new Angles( 1.5f, -2f, 0f );
		}
		else
		{
			var left = LocalAmmo() - 1;
			predictedShots++;
			viewModel?.Set( "b_empty", left <= 0 );
			punch += new Angles( -2.2f - Random.Shared.Float( 0f, 0.8f ), Random.Shared.Float( -0.6f, 0.6f ), 0f );
			MuzzleFlash( viewModel?.Muzzle );
		}

		viewModel?.Trigger( "b_attack" );
		PlaySound( stats.FireSound, pawn!.EyePosition );
	}

	bool LocalMeleeTraceHits()
	{
		if ( stats is null || pawn is null )
			return false;

		var start = pawn.EyePosition;
		return Scene.Trace.Ray( start, start + pawn.EyeRotation.Forward * stats.Range )
			.Radius( 6f )
			.IgnoreGameObjectHierarchy( GameObject )
			.WithoutTags( NexusPawn.NoclipTag )
			.Run().Hit;
	}

	/// <summary>
	/// The host validated an attack: body animation everywhere, sound and muzzle flash for everyone but the shooter
	/// (who predicted them), impact for all. Unreliable: a lost effect is harmless.
	/// </summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	public void ShowAttack( Vector3 hitPosition, Vector3 hitNormal, bool hit, bool hitPawn )
	{
		if ( Application.IsDedicatedServer )
			return;

		controller?.Renderer?.Animation.Parameters.TryTrigger( "b_attack" );

		var current = stats ?? ResolveStats();
		if ( current is null )
			return;

		if ( IsProxy )
		{
			PlaySound( current.FireSound, pawn?.EyePosition ?? WorldPosition );
			if ( !current.IsMelee )
				MuzzleFlash( WorldModelMuzzle() );
		}

		if ( hit )
			PlayImpact( current, hitPosition, hitNormal, hitPawn );
	}

	/// <summary>
	/// The host started a reload of <paramref name="seconds"/>: animations and the magazine sounds on every machine.
	/// </summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ShowReload( float seconds, bool wasEmpty )
	{
		if ( Application.IsDedicatedServer )
			return;

		controller?.Renderer?.Animation.Parameters.TryTrigger( "b_reload" );

		var current = stats ?? ResolveStats();
		if ( !IsProxy )
		{
			localReloadEnds = seconds;
			predictedShots = 0;
			viewModel?.Set( "b_empty", wasEmpty );
			viewModel?.Set( "reload_duration", seconds );
			viewModel?.Trigger( "b_reload" );
		}

		if ( current is not null && current.ReloadSounds.Count > 0 )
			_ = PlayReloadSounds( current.ReloadSounds, ++reloadToken );
	}

	/// <summary>
	/// The host resolved a shove: the swing is seen by everyone, heard by everyone but the owner (who predicted it).
	/// </summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	public void ShowShove( bool hit )
	{
		if ( Application.IsDedicatedServer )
			return;

		controller?.Renderer?.Animation.Parameters.TryTrigger( "b_attack" );

		var current = stats ?? ResolveStats();
		if ( current is null || pawn is null )
			return;

		if ( IsProxy )
			PlaySound( current.FireSound, pawn.EyePosition );

		if ( hit )
			PlaySound( "sounds/impacts/melee/impact-melee-cloth.sound", pawn.EyePosition + pawn.EyeRotation.Forward * 40f );
	}

	async Task PlayReloadSounds( IReadOnlyList<(float Seconds, string Sound)> sounds, int token )
	{
		var elapsed = 0f;
		foreach ( var (seconds, sound) in sounds )
		{
			if ( seconds > elapsed )
				await Task.DelaySeconds( seconds - elapsed );

			// A newer reload or a weapon change cancels the rest.
			if ( token != reloadToken || !GameObject.IsValid() )
				return;

			elapsed = seconds;
			PlaySound( sound, pawn?.EyePosition ?? WorldPosition );
		}
	}

	WeaponStats? ResolveStats()
	{
		var definition = pawn is null || string.IsNullOrEmpty( pawn.EquippedWeaponId ) ? null : NexusServer.Current?.Items?.Get( pawn.EquippedWeaponId );
		return definition is null ? null : WeaponStats.From( definition );
	}

	void PlayImpact( WeaponStats current, Vector3 position, Vector3 normal, bool hitPawn )
	{
		var surface = hitPawn ? Surface.FindByName( FleshSurface ) : TraceSurface( position, normal );
		surface ??= ResourceLibrary.Get<Surface>( DefaultSurface );
		var rotation = Rotation.LookAt( normal.IsNearZeroLength ? Vector3.Up : normal );

		if ( current.IsMelee )
		{
			if ( !string.IsNullOrEmpty( current.HitSound ) )
				PlaySound( current.HitSound, position );
			else if ( surface?.SoundCollection.ImpactHard is { } impact )
				Sound.Play( impact, position );

			SpawnEffect( surface?.PrefabCollection.BluntImpact, position, rotation );
			return;
		}

		if ( surface?.SoundCollection.Bullet is { } bullet )
			Sound.Play( bullet, position );

		SpawnEffect( surface?.PrefabCollection.BulletImpact, position, rotation );
		if ( !hitPawn )
			SpawnEffect( surface?.PrefabCollection.BulletImpactDecal, position, rotation );
	}

	Surface? TraceSurface( Vector3 position, Vector3 normal )
	{
		if ( normal.IsNearZeroLength )
			return null;

		var result = Scene.Trace.Ray( position + normal * 4f, position - normal * 4f )
			.WithoutTags( NexusPawn.NoclipTag )
			.Run();
		return result.Hit ? result.Surface : null;
	}

	static void SpawnEffect( GameObject? prefab, Vector3 position, Rotation rotation )
	{
		if ( !prefab.IsValid() )
			return;

		var effect = prefab.Clone( new CloneConfig { Transform = new Transform( position, rotation ), StartEnabled = true } );
		if ( effect.IsValid() )
			effect.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
	}

	Transform? WorldModelMuzzle()
	{
		if ( !worldModel.IsValid() )
			return null;

		var renderer = worldModel.GetComponent<SkinnedModelRenderer>();
		return renderer?.GetAttachment( "muzzle", true ) ?? worldModel.WorldTransform;
	}

	void MuzzleFlash( Transform? muzzle )
	{
		if ( muzzle is not { } at )
			return;

		var flash = Scene.CreateObject( true );
		flash.Name = "Muzzle Flash";
		flash.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		flash.NetworkMode = NetworkMode.Never;
		flash.WorldPosition = at.Position + at.Rotation.Forward * 2f;

		var light = flash.AddComponent<PointLight>();
		light.LightColor = new Color( 1f, 0.78f, 0.45f ) * 4f;
		light.Radius = 180f;
		light.Shadows = false;

		_ = DestroyAfter( flash, 0.05f );
	}

	async Task DestroyAfter( GameObject target, float seconds )
	{
		await Task.DelaySeconds( seconds );
		if ( target.IsValid() )
			target.Destroy();
	}

	static void PlaySound( string? sound, Vector3 position )
	{
		if ( !string.IsNullOrEmpty( sound ) )
			Sound.Play( sound, position );
	}

	void UpdateViewModelMotion()
	{
		var dt = Time.Delta;
		var decay = MathF.Exp( -dt * 9f );
		punch = new Angles( punch.pitch * decay, punch.yaw * decay, punch.roll * decay );
		thrust = MathF.Max( 0f, thrust - dt * 3.5f );

		if ( viewModel is null || !viewModel.IsValid || pawn is null || controller is null )
			return;

		viewModel.Visible = !controller.ThirdPerson && !pawn.IsDead && !pawn.IsObserver && CharacterClient.Current is { InMenu: false };

		var lowered = !pawn.IsWeaponRaised || pawn.IsIncapacitated || LowerRequested;
		lowerBlend = lowerBlend.LerpTo( lowered ? 1f : 0f, dt * 8f );

		// Stride bob, scaled by horizontal speed, only on the ground.
		var speed = controller.Velocity.WithZ( 0f ).Length;
		var grounded = controller.IsOnGround;
		bobAmount = bobAmount.LerpTo( grounded ? Math.Clamp( speed / 220f, 0f, 1.2f ) : 0f, dt * 6f );
		if ( grounded )
			bobTime += dt * (4f + speed * 0.035f);

		// Look inertia: the weapon lags a little behind fast turns.
		var eyes = controller.EyeAngles;
		var target = Vector2.Zero;
		if ( hasLastEyeAngles && dt > 0f )
		{
			var yaw = Angles.NormalizeAngle( eyes.yaw - lastEyeAngles.yaw );
			var pitch = eyes.pitch - lastEyeAngles.pitch;
			target = new Vector2( Math.Clamp( -yaw * 0.25f, -3f, 3f ), Math.Clamp( pitch * 0.25f, -3f, 3f ) );
		}

		lastEyeAngles = eyes;
		hasLastEyeAngles = true;
		sway = Vector2.Lerp( sway, target, Math.Clamp( dt * 10f, 0f, 1f ) );
	}

	const float ViewModelNearPlane = 1f;

	int ICameraModifier.CameraOrder => 200;

	void ICameraModifier.ModifyCamera( CameraComponent camera, ref CameraView view )
	{
		if ( IsProxy || Scene.Camera != camera || controller is null || controller.ThirdPerson )
			return;

		// View model hands sit a few units in front of the eye: a map camera's near plane (often 10+) would clip them.
		if ( viewModel is not null && viewModel.Visible )
			view.ZNear = MathF.Min( view.ZNear, ViewModelNearPlane );

		// Recoil kicks the view only, never the aim the host traces with.
		if ( MathF.Abs( punch.pitch ) + MathF.Abs( punch.yaw ) > 0.01f )
			view.Rotation *= punch.ToRotation();
	}

	void ICameraModifier.PostCameraSetup( CameraComponent camera, in CameraView view )
	{
		if ( IsProxy || Scene.Camera != camera || viewModel is null || !viewModel.Visible )
			return;

		var position = Vector3.Zero;
		var angles = Angles.Zero;

		// Lowered pose: down and turned inwards (docs/04-mecaniques.md §8: lowered by default).
		position += new Vector3( -1f, 1.5f, -1.5f ) * lowerBlend;
		angles += new Angles( 14f, 22f, -12f ) * lowerBlend;

		var vertical = MathF.Sin( bobTime * 2f ) * 0.35f * bobAmount;
		var lateral = MathF.Sin( bobTime ) * 0.55f * bobAmount;
		position += new Vector3( 0f, lateral, vertical );
		angles += new Angles( vertical * 1.5f, lateral * 1.2f, lateral * 2f );

		position += new Vector3( 0f, sway.x * 0.25f, sway.y * 0.25f );
		angles += new Angles( sway.y * 0.6f, sway.x * 0.6f, sway.x * 1.2f );

		position += Vector3.Forward * (MathF.Sin( thrust * MathF.PI ) * 7f);

		viewModel.Place( camera, view, new Transform( position, angles.ToRotation() ) );
	}
}
