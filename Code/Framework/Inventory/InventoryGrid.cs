#nullable enable

using System;
using Nexus.Items;

namespace Nexus.Inventory;

/// <summary>
/// Pure grid placement math for <see cref="InventoryRecord"/> (docs/04-mecaniques.md §3.1).
/// Shared logic that never mutates state.
/// </summary>
public static class InventoryGrid
{
	public static (int Width, int Height) GetSize( ItemDefinition? definition )
	{
		if ( definition is null )
			return (1, 1);

		return (Math.Max( 1, definition.Width ), Math.Max( 1, definition.Height ));
	}

	public static bool CanPlace(
		InventoryRecord inventory,
		ItemRegistry items,
		int x,
		int y,
		int width,
		int height,
		Guid? ignoreInstanceId = null )
	{
		if ( width < 1 || height < 1 )
			return false;

		if ( x < 0 || y < 0 || x + width > inventory.Width || y + height > inventory.Height )
			return false;

		foreach ( var existing in inventory.Items )
		{
			if ( ignoreInstanceId is not null && existing.Id == ignoreInstanceId.Value )
				continue;

			var (ew, eh) = GetSize( items.Get( existing.Definition ) );
			if ( Overlaps( x, y, width, height, existing.X, existing.Y, ew, eh ) )
				return false;
		}

		return true;
	}

	public static bool FindFreeSlot(
		InventoryRecord inventory,
		ItemRegistry items,
		int width,
		int height,
		out int foundX,
		out int foundY )
	{
		for ( var y = 0; y <= inventory.Height - height; y++ )
		{
			for ( var x = 0; x <= inventory.Width - width; x++ )
			{
				if ( CanPlace( inventory, items, x, y, width, height ) )
				{
					foundX = x;
					foundY = y;
					return true;
				}
			}
		}

		foundX = -1;
		foundY = -1;
		return false;
	}

	public static ItemInstance? GetItemAt( InventoryRecord inventory, ItemRegistry items, int x, int y )
	{
		foreach ( var existing in inventory.Items )
		{
			var (ew, eh) = GetSize( items.Get( existing.Definition ) );
			if ( x >= existing.X && x < existing.X + ew && y >= existing.Y && y < existing.Y + eh )
				return existing;
		}

		return null;
	}

	static bool Overlaps( int ax, int ay, int aw, int ah, int bx, int by, int bw, int bh )
	{
		return ax < bx + bw && ax + aw > bx && ay < by + bh && ay + ah > by;
	}
}
