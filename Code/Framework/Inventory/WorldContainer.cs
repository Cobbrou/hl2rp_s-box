#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Interaction;

namespace Nexus.Inventory;

/// <summary>
/// A persistent container placed in a map (locker, crate, cabinet…). Identified by <see cref="ContainerId"/>
/// in <see cref="Persistence.WorldStateRecord"/> so its inventory survives restarts (docs/06-modele-donnees.md §8).
/// The inventory itself is never synced: players receive it only while viewing it via <see cref="InventoryNet"/>.
/// </summary>
[Title( "World Container" ), Category( "Nexus" ), Icon( "inventory" )]
public sealed class WorldContainer : Component, IInteractable
{
	public const string TagName = "nexus_world_container";

	/// <summary>
	/// Stable ID unique within the map (e.g. <c>block_b_locker_1</c>). Never rename once persisted.
	/// </summary>
	[Property] public string ContainerId { get; set; } = "";

	/// <summary>
	/// Localization token shown in the HUD and as the secondary inventory title.
	/// </summary>
	[Property] public string DisplayName { get; set; } = "#ui.container.locker";

	[Property] public int Width { get; set; } = 6;
	[Property] public int Height { get; set; } = 4;

	/// <summary>
	/// Maximum world-unit reach to open and keep using this container (0 = server default).
	/// </summary>
	[Property] public float InteractRange { get; set; } = 140f;

	[Sync( SyncFlags.FromHost )]
	public bool IsLocked { get; set; }

	/// <summary>
	/// Host-only link to the persisted <see cref="InventoryRecord"/>.
	/// </summary>
	internal Guid HostInventoryId { get; set; }

	protected override void OnStart()
	{
		GameObject.Tags.Add( TagName );
	}

	public string GetDisplayLabel()
	{
		var raw = string.IsNullOrEmpty( DisplayName ) ? "#ui.inventory.container" : DisplayName;
		var translated = raw.StartsWith( '#' ) ? Language.GetPhrase( raw[1..] ) : raw;
		return string.IsNullOrEmpty( translated ) ? raw : translated;
	}

	public string GetInteractionTitle() => GetDisplayLabel();

	public float GetInteractionRange() => InteractRange;

	public IEnumerable<InteractionOption> GetInteractionOptions( PlayerContext ctx )
	{
		yield return new InteractionOption
		{
			Id = "open",
			LabelKey = "ui.interact.open_container",
			DurationSeconds = 0.5f,
			ProgressLabelKey = "ui.progress.opening_container",
			Order = 10
		};
	}

	public Task<string?> ExecuteInteraction( PlayerContext ctx, string optionId )
	{
		if ( !string.Equals( optionId, "open", StringComparison.OrdinalIgnoreCase ) )
			return Task.FromResult<string?>( null );

		if ( ctx.Server.WorldContainers is null )
			return Task.FromResult<string?>( "err.generic" );

		var result = ctx.Server.WorldContainers.TryOpen( ctx, this );
		return Task.FromResult( result.Ok ? null : result.MessageKey );
	}
}
