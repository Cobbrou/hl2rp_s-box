#nullable enable

using System;

namespace Nexus.Player;

/// <summary>
/// The local player's first-person weapon: the weapon's view model with the first-person arms bone-merged onto it,
/// drawn in the overlay layer (never clips into walls) and never networked. Owned by <see cref="PawnWeapon"/>.
/// </summary>
public sealed class WeaponViewModel
{
	public const string ArmsModel = "weapons/shared/first_person/v_first_person_arms_human.vmdl";

	/// <summary>
	/// Body groups of the arms model that draw hands and sleeves (the default mask draws nothing).
	/// </summary>
	const ulong ArmsBodyGroups = 21;

	/// <summary>
	/// Horizontal field of view (at 16:9) the view models are framed for, whatever the player's FOV.
	/// </summary>
	const float FramingFieldOfView = 90f;

	readonly GameObject root;
	readonly SkinnedModelRenderer weapon;
	readonly SkinnedModelRenderer? arms;

	public WeaponViewModel( Scene scene, WeaponStats stats )
	{
		root = scene.CreateObject( true );
		root.Name = "Weapon View Model";
		root.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		root.NetworkMode = NetworkMode.Never;

		weapon = root.AddComponent<SkinnedModelRenderer>();
		weapon.Model = Model.Load( stats.ViewModel );
		weapon.Tint = stats.ModelTint;
		if ( stats.ViewBodyGroups is { } groups )
			weapon.BodyGroups = groups;
		weapon.CreateBoneObjects = false;
		weapon.UseAnimGraph = true;
		if ( !string.IsNullOrEmpty( stats.ViewGraph ) )
			weapon.Animation.Graph = Sandbox.Animation.Graph.Load( stats.ViewGraph );
		SetupOverlay( weapon );

		var armsObject = scene.CreateObject( true );
		armsObject.Name = "Arms";
		armsObject.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		armsObject.NetworkMode = NetworkMode.Never;
		armsObject.SetParent( root, false );

		arms = armsObject.AddComponent<SkinnedModelRenderer>();
		arms.Model = Model.Load( ArmsModel );
		arms.BodyGroups = ArmsBodyGroups;
		arms.UseAnimGraph = false;
		arms.BoneMergeTarget = weapon;
		SetupOverlay( arms );
	}

	public bool IsValid => root.IsValid();

	public bool Visible
	{
		get => root.Enabled;
		set
		{
			if ( root.IsValid() && root.Enabled != value )
				root.Enabled = value;
		}
	}

	/// <summary>
	/// World transform of the muzzle attachment, if the model has one.
	/// </summary>
	public Transform? Muzzle => weapon.IsValid() ? weapon.GetAttachment( "muzzle", true ) : null;

	public void Trigger( string parameter )
	{
		if ( weapon.IsValid() )
			weapon.Animation.Parameters.TryTrigger( parameter );
	}

	public void Set( string parameter, bool value )
	{
		if ( weapon.IsValid() )
			weapon.Animation.Parameters.TrySet( parameter, value );
	}

	public void Set( string parameter, float value )
	{
		if ( weapon.IsValid() )
			weapon.Animation.Parameters.TrySet( parameter, value );
	}

	/// <summary>
	/// Put the view model at <paramref name="offset"/> (local to the view) and stretch it along the view axis so it
	/// keeps the framing it was authored for at any field of view (the trick the engine's Sandbox weapons use).
	/// </summary>
	public void Place( CameraComponent camera, in CameraView view, Transform offset )
	{
		if ( !root.IsValid() )
			return;

		var depthScale = DepthScale( camera, view.FieldOfView );
		var render = new Transform( view.Position, view.Rotation, new Vector3( depthScale, 1f, 1f ) );
		root.WorldTransform = render.ToWorld( offset );
	}

	public void Destroy()
	{
		if ( root.IsValid() )
			root.Destroy();
	}

	static void SetupOverlay( ModelRenderer renderer )
	{
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		renderer.RenderOptions.Game = false;
		renderer.RenderOptions.Overlay = true;
	}

	static float DepthScale( CameraComponent camera, float renderFov )
	{
		if ( camera.Orthographic )
			return 1f;

		var targetTan = MathF.Tan( FramingFieldOfView.DegreeToRadian() * 0.5f ) * (9f / 16f);
		if ( camera.FovAxis == CameraComponent.Axis.Horizontal )
		{
			var viewport = camera.ScreenRect;
			if ( viewport.Width <= 0f || viewport.Height <= 0f )
				return 1f;

			targetTan *= viewport.Width / viewport.Height;
		}

		return targetTan / MathF.Tan( Math.Clamp( renderFov, 1f, 179f ).DegreeToRadian() * 0.5f );
	}
}
