#nullable enable

using System;
using Nexus.Characters;
using Nexus.Economy;
using Nexus.Inventory;
using Nexus.Items;
using Nexus.Items.Behaviors;
using Sandbox.UI;

namespace Nexus.UI;

/// <summary>
/// Grid inventory UI (docs/07-ui-ux.md §1): primary character grid, optional secondary container grid,
/// drag-and-drop placement with live footprint preview, hover tooltips and right-click context menus.
/// Never mutates state locally: every interaction sends a request via <see cref="InventoryNet"/>.
/// </summary>
[Title( "Inventory Panel" ), Category( "Nexus" ), Icon( "grid_view" )]
public sealed partial class InventoryPanel
{
	public const string ToggleAction = "Inventory";
	const int CellSize = 72;
	const int CellGap = 4;
	const int CellStride = CellSize + CellGap;

	public bool IsOpen { get; private set; }
	public static bool IsAnyOpen => Game.ActiveScene?.Get<InventoryPanel>()?.IsOpen ?? false;

	InventoryClient? Client => InventoryClient.Current;
	WalletClient? Wallet => WalletClient.Current;
	InventorySnapshot? Primary => Client?.Primary;
	InventorySnapshot? Secondary => Client?.Secondary;
	ItemRegistry? Items => NexusServer.Current?.Items;
	ItemBehaviorRegistry? Behaviors => NexusServer.Current?.ItemBehaviors;

	string WalletBalanceLabel => Language.GetPhrase( "ui.economy.balance", new Dictionary<string, object>
	{
		["Amount"] = (Wallet?.Balance ?? 0).ToString()
	} );

	bool Visible => CharacterClient.Current is { InMenu: false };

	ItemInstance? HoveredItem { get; set; }
	ItemInstance? ContextItem { get; set; }
	Guid ContextInvId { get; set; }
	float ContextX { get; set; }
	float ContextY { get; set; }
	float TooltipX { get; set; }
	float TooltipY { get; set; }

	ItemInstance? DragItem { get; set; }
	Guid DragSourceInvId { get; set; }
	float DragCursorX { get; set; }
	float DragCursorY { get; set; }

	Guid? HoverInvId { get; set; }
	int HoverX { get; set; } = -1;
	int HoverY { get; set; } = -1;

	int lastSecondaryOpenCount;

	protected override void OnUpdate()
	{
		if ( !Visible )
		{
			if ( IsOpen )
				Close();
			return;
		}

		// Auto-open when the host opens a secondary inventory (e.g. world container via E).
		var secCount = Client?.SecondaryOpenCount ?? 0;
		if ( secCount != lastSecondaryOpenCount )
		{
			lastSecondaryOpenCount = secCount;
			if ( Secondary is not null && !IsOpen )
				Open();
		}

		if ( !Chatbox.IsAnyOpen && !VendorPanel.IsAnyOpen && Input.Pressed( ToggleAction ) )
		{
			if ( IsOpen )
				Close();
			else
				Open();
		}

		if ( !IsOpen )
			return;

		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			if ( ContextItem is not null )
				ContextItem = null;
			else if ( DragItem is not null )
				CancelDrag();
			else
				Close();
		}

		// Track cursor position in UI pixels for tooltip and drag ghost.
		var mouseUi = ScreenToPanel( Mouse.Position );
		if ( DragItem is not null )
		{
			DragCursorX = mouseUi.x - GetItemPixelWidth( DragItem ) * 0.5f;
			DragCursorY = mouseUi.y - GetItemPixelHeight( DragItem ) * 0.5f;

			// If mouse was released outside any cell, cancel cleanly.
			if ( !Input.Down( "Attack1" ) )
				FinishDragAtHover();
		}
		else if ( HoveredItem is not null )
		{
			TooltipX = mouseUi.x + 18f;
			TooltipY = mouseUi.y + 18f;
		}
	}

	public void Open()
	{
		IsOpen = true;
		ContextItem = null;
		CancelDrag();
		InventoryNet.RequestRefresh();
		WalletNet.RequestRefresh();
	}

	public void Close()
	{
		IsOpen = false;
		HoveredItem = null;
		ContextItem = null;
		CancelDrag();

		if ( Secondary is not null )
			InventoryNet.RequestCloseSecondary();
	}

	void CloseSecondary()
	{
		ContextItem = null;
		CancelDrag();
		InventoryNet.RequestCloseSecondary();
	}

	void OnBackdropClick()
	{
		if ( ContextItem is not null )
			ContextItem = null;
	}

	void StopPropagation( PanelEvent e )
	{
		e.StopPropagation();
	}

	void OnCellHover( Guid invId, int x, int y )
	{
		HoverInvId = invId;
		HoverX = x;
		HoverY = y;
	}

	void OnItemHover( Guid invId, ItemInstance item )
	{
		HoverInvId = invId;
		HoverX = item.X;
		HoverY = item.Y;
		HoveredItem = item;
	}

	void OnItemLeave( ItemInstance item )
	{
		if ( HoveredItem?.Id == item.Id )
			HoveredItem = null;
	}

	void OnItemMouseDown( Guid invId, ItemInstance item, PanelEvent e )
	{
		if ( e is MousePanelEvent me && me.MouseButton != MouseButtons.Left )
			return;

		ContextItem = null;
		DragSourceInvId = invId;
		DragItem = item;
		HoverInvId = invId;
		HoverX = item.X;
		HoverY = item.Y;
		var mouseUi = ScreenToPanel( Mouse.Position );
		DragCursorX = mouseUi.x - GetItemPixelWidth( item ) * 0.5f;
		DragCursorY = mouseUi.y - GetItemPixelHeight( item ) * 0.5f;
	}

	void OnCellDrop( Guid invId, int x, int y )
	{
		if ( DragItem is null )
			return;

		HoverInvId = invId;
		HoverX = x;
		HoverY = y;
		FinishDragAtHover();
	}

	void FinishDragAtHover()
	{
		if ( DragItem is null )
			return;

		var item = DragItem;
		var fromInv = DragSourceInvId;
		var toInv = HoverInvId;
		var tx = HoverX;
		var ty = HoverY;
		CancelDrag();

		if ( toInv is null || tx < 0 || ty < 0 )
			return;

		if ( fromInv == toInv.Value && item.X == tx && item.Y == ty )
			return;

		InventoryNet.RequestMove( fromInv.ToString(), item.Id.ToString(), toInv.Value.ToString(), tx, ty );
	}

	void CancelDrag()
	{
		DragItem = null;
		DragSourceInvId = Guid.Empty;
	}

	void OnItemRightClick( Guid invId, ItemInstance item )
	{
		CancelDrag();
		HoveredItem = null;
		ContextInvId = invId;
		ContextItem = item;
		var mouseUi = ScreenToPanel( Mouse.Position );
		ContextX = mouseUi.x;
		ContextY = mouseUi.y;
	}

	void RunBehaviorAction( string actionId )
	{
		if ( ContextItem is null )
			return;

		InventoryNet.RequestAction( ContextInvId.ToString(), ContextItem.Id.ToString(), actionId );
		ContextItem = null;
	}

	void RunGiveAction()
	{
		if ( ContextItem is null )
			return;

		InventoryNet.RequestGive( ContextInvId.ToString(), ContextItem.Id.ToString() );
		ContextItem = null;
	}

	void RunDropAction()
	{
		if ( ContextItem is null )
			return;

		InventoryNet.RequestDrop( ContextInvId.ToString(), ContextItem.Id.ToString() );
		ContextItem = null;
	}

	string GetCellHighlightClass( InventorySnapshot inv, int cx, int cy )
	{
		if ( DragItem is null || HoverInvId != inv.Id || HoverX < 0 || HoverY < 0 )
			return "";

		var def = Items?.Get( DragItem.Definition );
		var (w, h) = InventoryGrid.GetSize( def );
		if ( cx < HoverX || cx >= HoverX + w || cy < HoverY || cy >= HoverY + h )
			return "";

		return CanPreviewPlace( inv, DragItem, def, HoverX, HoverY ) ? "drop-ok" : "drop-bad";
	}

	bool CanPreviewPlace( InventorySnapshot inv, ItemInstance item, ItemDefinition? def, int tx, int ty )
	{
		if ( Items is null )
			return false;

		var temp = new InventoryRecord { Id = inv.Id, Width = inv.Width, Height = inv.Height, Items = inv.Items };
		var targetItem = InventoryGrid.GetItemAt( temp, Items, tx, ty );
		if ( targetItem is not null
			&& targetItem.Id != item.Id
			&& def is not null
			&& def.IsStackable()
			&& string.Equals( targetItem.Definition, item.Definition, StringComparison.OrdinalIgnoreCase )
			&& item.Data.Count == 0
			&& targetItem.Data.Count == 0
			&& targetItem.Quantity < def.MaxStack )
		{
			return true;
		}

		var (w, h) = InventoryGrid.GetSize( def );
		var ignore = DragSourceInvId == inv.Id ? item.Id : (Guid?)null;
		return InventoryGrid.CanPlace( temp, Items, tx, ty, w, h, ignore );
	}

	int GridPixelWidth( InventorySnapshot inv ) => inv.Width * CellStride - CellGap;
	int GridPixelHeight( InventorySnapshot inv ) => inv.Height * CellStride - CellGap;

	int GetItemPixelWidth( ItemInstance item )
	{
		var (w, _) = InventoryGrid.GetSize( Items?.Get( item.Definition ) );
		return w * CellStride - CellGap;
	}

	int GetItemPixelHeight( ItemInstance item )
	{
		var (_, h) = InventoryGrid.GetSize( Items?.Get( item.Definition ) );
		return h * CellStride - CellGap;
	}

	string GetItemName( ItemInstance item )
	{
		var def = Items?.Get( item.Definition );
		return def is not null ? TranslateToken( def.DisplayName ) : item.Definition;
	}

	string GetItemDescription( ItemInstance item )
	{
		var def = Items?.Get( item.Definition );
		return def is not null ? TranslateToken( def.Description ) : "";
	}

	string GetItemSizeLabel( ItemInstance item )
	{
		var (w, h) = InventoryGrid.GetSize( Items?.Get( item.Definition ) );
		return $"{w} × {h}";
	}

	string GetItemAccent( ItemInstance item )
	{
		var def = Items?.Get( item.Definition );
		return def is not null ? def.Tint.Hex : "#9e9985";
	}

	string? GetItemIconPath( ItemInstance item )
	{
		var icon = Items?.Get( item.Definition )?.Icon;
		return icon is not null ? icon.ResourcePath : null;
	}

	bool IsEquipped( ItemInstance item ) => item.GetBool( WeaponBehavior.EquippedKey );

	bool IsIllegal( ItemInstance item ) => Items?.Get( item.Definition )?.HasFlag( "illegal" ) ?? false;

	List<ItemActionInfo> GetContextActions( ItemInstance item )
	{
		var def = Items?.Get( item.Definition );
		var behavior = def is not null ? Behaviors?.Get( def.Behavior ) : null;
		if ( def is null || behavior is null )
			return new List<ItemActionInfo>();

		return behavior.GetActions( item, def ).OrderBy( a => a.Order ).ToList();
	}

	List<KeyValuePair<string, string>> GetTooltipLines( ItemInstance item )
	{
		var lines = new List<KeyValuePair<string, string>>();
		var def = Items?.Get( item.Definition );
		var behavior = def is not null ? Behaviors?.Get( def.Behavior ) : null;
		if ( def is null || behavior is null )
			return lines;

		foreach ( var (key, val) in behavior.GetTooltipLines( item, def ) )
			lines.Add( new( TranslateToken( key ), TranslateToken( val ) ) );

		return lines;
	}

	static string TranslateToken( string token )
	{
		if ( string.IsNullOrEmpty( token ) )
			return "";

		var clean = token.StartsWith( '#' ) ? token[1..] : token;
		if ( token.StartsWith( '#' ) || clean.Contains( '.' ) )
		{
			var translated = Language.GetPhrase( clean );
			if ( !string.IsNullOrEmpty( translated ) )
				return translated;
		}

		return token;
	}

	Vector2 ScreenToPanel( Vector2 screen )
	{
		var scale = Panel?.ScaleFromScreen ?? 1f;
		return screen * scale;
	}

	protected override int BuildHash()
	{
		return HashCode.Combine(
			Visible,
			IsOpen,
			Client?.Version ?? -1,
			HoveredItem?.Id,
			ContextItem?.Id,
			DragItem?.Id,
			HoverInvId,
			HashCode.Combine( Wallet?.Version ?? -1, HoverX, HoverY, (int)DragCursorX, (int)DragCursorY, (int)TooltipX, (int)TooltipY )
		);
	}
}
