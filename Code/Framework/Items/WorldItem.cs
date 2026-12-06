#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Interaction;

namespace Nexus.Items;

/// <summary>
/// Physical representation of a dropped <see cref="ItemInstance"/> in the world (docs/04-mecaniques.md §3.4).
/// Only public visual properties are synced; the full <see cref="HostInstance"/> (including <c>Data</c> such as
/// <c>innerInventoryId</c> or CID fields) stays strictly on the host.
/// </summary>
[Title( "World Item" ), Category( "Nexus" ), Icon( "deployed_code" )]
public sealed class WorldItem : Component, IInteractable
{
	public const string DefaultModelPath = "models/dev/box.vmdl";
	public const string TagName = "nexus_world_item";

	[Sync( SyncFlags.FromHost ), Change( nameof( OnVisualChanged ) )]
	public string DefinitionId { get; set; } = "";

	[Sync( SyncFlags.FromHost )]
	public int Quantity { get; set; } = 1;

	[Sync( SyncFlags.FromHost ), Change( nameof( OnVisualChanged ) )]
	public string ModelPath { get; set; } = DefaultModelPath;

	[Sync( SyncFlags.FromHost ), Change( nameof( OnVisualChanged ) )]
	public float ModelScale { get; set; } = 0.25f;

	[Sync( SyncFlags.FromHost ), Change( nameof( OnVisualChanged ) )]
	public Color Tint { get; set; } = Color.White;

	/// <summary>
	/// Staff-marked persistent world items are skipped by automatic ground cleanup.
	/// </summary>
	[Sync( SyncFlags.FromHost )]
	public bool IsPersistent { get; set; }

	/// <summary>
	/// Host-only live item instance carried by this prop. Always null on clients.
	/// </summary>
	internal ItemInstance? HostInstance { get; set; }

	/// <summary>
	/// Host-only spawn timestamp used for automatic cleanup.
	/// </summary>
	internal DateTime SpawnedAtUtc { get; set; }

	protected override void OnStart()
	{
		GameObject.Tags.Add( TagName );
		ApplyVisuals();
	}

	void OnVisualChanged()
	{
		ApplyVisuals();
	}

	public void ApplyVisuals()
	{
		var path = string.IsNullOrEmpty( ModelPath ) ? DefaultModelPath : ModelPath;
		var model = Model.Load( path ) ?? Model.Load( DefaultModelPath );

		var scale = MathF.Max( 0.05f, ModelScale );
		WorldScale = new Vector3( scale, scale, scale );

		var renderer = GameObject.GetOrAddComponent<ModelRenderer>();
		if ( model is not null )
			renderer.Model = model;
		renderer.Tint = Tint;

		var hasModelPhysics = model?.Physics?.Parts is { Count: > 0 };
		if ( hasModelPhysics )
		{
			if ( GameObject.GetComponent<BoxCollider>() is { } oldBox )
				oldBox.Destroy();

			var collider = GameObject.GetOrAddComponent<ModelCollider>();
			collider.Model = model;
		}
		else
		{
			if ( GameObject.GetComponent<ModelCollider>() is { } oldModelCollider )
				oldModelCollider.Destroy();

			var box = GameObject.GetOrAddComponent<BoxCollider>();
			var bounds = model?.Bounds ?? BBox.FromPositionAndSize( Vector3.Zero, new Vector3( 50f, 50f, 50f ) );
			box.Center = bounds.Center;
			box.Scale = bounds.Size;
		}

		// Only the host simulates physics; clients receive the networked transform.
		if ( !IsProxy )
		{
			var body = GameObject.GetOrAddComponent<Rigidbody>();
			body.MotionEnabled = true;
		}
	}

	/// <summary>
	/// Localized display name for HUD labels (e.g. "Breen's Water ×2").
	/// </summary>
	public string GetDisplayLabel()
	{
		var def = NexusServer.Current?.Items?.Get( DefinitionId );
		var raw = def?.DisplayName ?? DefinitionId;
		var name = raw.StartsWith( '#' ) ? Language.GetPhrase( raw[1..] ) : raw;
		if ( string.IsNullOrEmpty( name ) )
			name = DefinitionId;

		return Quantity > 1 ? $"{name} ×{Quantity}" : name;
	}

	public string GetInteractionTitle() => GetDisplayLabel();

	public IEnumerable<InteractionOption> GetInteractionOptions( PlayerContext ctx )
	{
		yield return new InteractionOption
		{
			Id = "pickup",
			LabelKey = "ui.interact.pickup",
			Order = 10
		};
		yield return new InteractionOption
		{
			Id = "examine",
			LabelKey = "ui.interact.examine",
			Order = 20
		};
	}

	public async Task<string?> ExecuteInteraction( PlayerContext ctx, string optionId )
	{
		if ( string.Equals( optionId, "pickup", StringComparison.OrdinalIgnoreCase ) )
		{
			if ( ctx.Server.WorldItems is null )
				return "err.generic";

			var result = await ctx.Server.WorldItems.TryPickup( ctx, this );
			if ( result.MessageKey is not null )
				ctx.Notify( result.MessageKey, result.Args );
			return null;
		}

		if ( string.Equals( optionId, "examine", StringComparison.OrdinalIgnoreCase ) )
		{
			var def = ctx.Server.Items?.Get( DefinitionId );
			var descToken = def?.Description ?? "";
			var body = descToken.StartsWith( '#' ) ? Language.GetPhrase( descToken[1..] ) : descToken;
			ctx.Server.Interaction?.ShowInspect( ctx.Connection, GetDisplayLabel(), body );
			return null;
		}

		return null;
	}
}
