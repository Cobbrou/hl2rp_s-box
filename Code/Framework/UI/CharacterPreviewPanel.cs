#nullable enable

using System;
using Sandbox.UI;

namespace Nexus.UI;

/// <summary>
/// Interactive 3D character preview built on <see cref="ScenePanel"/> and an isolated <see cref="SceneWorld"/>
/// (docs/07-ui-ux.md §1). Supports gentle turntable rotation and horizontal mouse-drag inspection.
/// </summary>
public sealed class CharacterPreviewPanel : ScenePanel
{
	public string? ModelPath { get; set; }

	SceneWorld? previewWorld;
	SceneModel? previewModel;
	string? loadedModelPath;

	float yaw = 162f;
	bool dragging;
	Vector2 lastPointer;

	public CharacterPreviewPanel()
	{
		AddClass( "char-preview-scene" );
		EnsureWorld();
	}

	void EnsureWorld()
	{
		if ( previewWorld is not null )
			return;

		previewWorld = new SceneWorld();
		World = previewWorld;

		// Cold Eastern-European key light + subtle warm rim light to sculpt the silhouette.
		_ = new SceneDirectionalLight( previewWorld, new Angles( 32f, 145f, 0f ).ToRotation(), new Color( 0.72f, 0.80f, 0.88f ) * 1.6f )
		{
			SkyColor = new Color( 0.14f, 0.18f, 0.22f )
		};
		_ = new SceneLight( previewWorld, new Vector3( 65f, -55f, 75f ), 240f, new Color( 0.86f, 0.78f, 0.62f ) * 1.4f );
		_ = new SceneLight( previewWorld, new Vector3( -70f, 45f, 65f ), 220f, new Color( 0.36f, 0.68f, 0.82f ) * 1.15f );

		Camera.World = previewWorld;
		Camera.FieldOfView = 34f;
		Camera.ZNear = 4f;
		Camera.ZFar = 600f;
		Camera.BackgroundColor = Color.Transparent;
		Camera.AmbientLightColor = new Color( 0.18f, 0.21f, 0.25f );
		Camera.Position = new Vector3( 104f, 0f, 44f );
		Camera.Rotation = Rotation.LookAt( new Vector3( 0f, 0f, 38f ) - Camera.Position, Vector3.Up );
	}

	public override void Tick()
	{
		base.Tick();

		EnsureWorld();
		SyncModel();

		if ( previewModel is null )
			return;

		if ( !dragging )
			yaw = (yaw + Time.Delta * 12f) % 360f;

		previewModel.Transform = new Transform( Vector3.Zero, Rotation.FromYaw( yaw ) );
		previewModel.Update( Time.Delta );
	}

	void SyncModel()
	{
		if ( string.Equals( loadedModelPath, ModelPath, StringComparison.OrdinalIgnoreCase ) )
			return;

		loadedModelPath = ModelPath;
		previewModel?.Delete();
		previewModel = null;

		if ( previewWorld is null || string.IsNullOrWhiteSpace( ModelPath ) )
			return;

		var model = Model.Load( ModelPath );
		if ( model is null || model.IsError )
			return;

		previewModel = new SceneModel( previewWorld, model, new Transform( Vector3.Zero, Rotation.FromYaw( yaw ) ) );
		previewModel.UseAnimGraph = true;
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
		previewModel?.Delete();
		previewModel = null;
		previewWorld?.Delete();
		previewWorld = null;
		base.OnDeleted();
	}
}
