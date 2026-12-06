#nullable enable

using System;
using Sandbox.UI;

namespace Nexus.UI;

/// <summary>
/// Interactive 3D character preview built on <see cref="ScenePanel.RenderScene"/> using a dedicated lightweight
/// local <see cref="Scene"/> (verified on Engine 26.12.01 — avoids obsolete <c>ScenePanel.World</c> APIs).
/// Supports gentle turntable rotation and horizontal mouse-drag inspection.
/// </summary>
public sealed class CharacterPreviewPanel : ScenePanel
{
	public string? ModelPath { get; set; }

	Scene? previewScene;
	GameObject? modelObject;
	SkinnedModelRenderer? modelRenderer;
	string? loadedModelPath;

	float yaw = -18f;
	bool dragging;
	Vector2 lastPointer;

	public CharacterPreviewPanel()
	{
		AddClass( "char-preview-scene" );
		EnsureScene();
	}

	void EnsureScene()
	{
		if ( previewScene is not null )
			return;

		previewScene = new Scene();
		using ( previewScene.Push() )
		{
			var camObj = previewScene.CreateObject();
			camObj.Name = "PreviewCamera";
			camObj.WorldPosition = new Vector3( 104f, 0f, 44f );
			camObj.WorldRotation = Rotation.LookAt( new Vector3( 0f, 0f, 38f ) - camObj.WorldPosition, Vector3.Up );
			var cam = camObj.AddComponent<CameraComponent>();
			cam.IsMainCamera = true;
			cam.FieldOfView = 34f;
			cam.ZNear = 4f;
			cam.ZFar = 600f;
			cam.BackgroundColor = Color.Transparent;

			var keyObj = previewScene.CreateObject();
			keyObj.Name = "KeyLight";
			keyObj.WorldRotation = new Angles( 32f, 145f, 0f ).ToRotation();
			var key = keyObj.AddComponent<DirectionalLight>();
			key.LightColor = new Color( 0.72f, 0.80f, 0.88f ) * 1.4f;
			key.SkyColor = new Color( 0.22f, 0.26f, 0.30f );
			key.Shadows = false;

			var warmObj = previewScene.CreateObject();
			warmObj.Name = "WarmRim";
			warmObj.WorldPosition = new Vector3( 65f, -55f, 75f );
			var warm = warmObj.AddComponent<PointLight>();
			warm.LightColor = new Color( 0.88f, 0.78f, 0.62f ) * 1.35f;
			warm.Radius = 260f;
			warm.Shadows = false;

			var coolObj = previewScene.CreateObject();
			coolObj.Name = "CoolFill";
			coolObj.WorldPosition = new Vector3( -70f, 45f, 65f );
			var cool = coolObj.AddComponent<PointLight>();
			cool.LightColor = new Color( 0.36f, 0.68f, 0.82f ) * 1.1f;
			cool.Radius = 240f;
			cool.Shadows = false;

			modelObject = previewScene.CreateObject();
			modelObject.Name = "PreviewCharacter";
			modelObject.WorldPosition = Vector3.Zero;
			modelObject.WorldRotation = Rotation.FromYaw( yaw );
			modelRenderer = modelObject.AddComponent<SkinnedModelRenderer>();
		}

		RenderScene = previewScene;
	}

	public override void Tick()
	{
		base.Tick();

		EnsureScene();
		SyncModel();

		if ( previewScene is null || modelObject is null || !modelObject.IsValid() )
			return;

		if ( !dragging )
			yaw = (yaw + Time.Delta * 12f) % 360f;

		modelObject.WorldRotation = Rotation.FromYaw( yaw );
		previewScene.GameTick( Time.Delta );
	}

	void SyncModel()
	{
		if ( string.Equals( loadedModelPath, ModelPath, StringComparison.OrdinalIgnoreCase ) )
			return;

		loadedModelPath = ModelPath;
		if ( modelRenderer is null || !modelRenderer.IsValid() )
			return;

		if ( string.IsNullOrWhiteSpace( ModelPath ) )
		{
			modelRenderer.Model = null;
			return;
		}

		var model = Model.Load( ModelPath );
		modelRenderer.Model = model is not null && !model.IsError ? model : null;
	}

	protected override void OnMouseDown( MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton == MouseButtons.Left )
		{
			dragging = true;
			lastPointer = Mouse.Position;
		}
	}

	protected override void OnMouseUp( MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( e.MouseButton == MouseButtons.Left )
			dragging = false;
	}

	protected override void OnMouseMove( MousePanelEvent e )
	{
		base.OnMouseMove( e );
		if ( !dragging )
			return;

		var delta = Mouse.Position - lastPointer;
		lastPointer = Mouse.Position;
		yaw = (yaw + delta.x * 0.65f) % 360f;
	}

	public override void OnDeleted()
	{
		RenderScene = null;
		previewScene?.Destroy();
		previewScene = null;
		modelObject = null;
		modelRenderer = null;
		base.OnDeleted();
	}
}
