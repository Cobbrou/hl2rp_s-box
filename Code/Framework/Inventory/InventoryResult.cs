#nullable enable

using System;
using Nexus.Items;

namespace Nexus.Inventory;

/// <summary>
/// Outcome of an <see cref="InventoryService"/> operation.
/// </summary>
public sealed class InventoryResult
{
	public bool Ok { get; private init; }
	public string? MessageKey { get; private init; }
	public Dictionary<string, string>? Args { get; private init; }
	public ItemInstance? Item { get; private init; }
	public Guid? OpenInventoryId { get; private init; }

	public static InventoryResult Success(
		string? messageKey = null,
		Dictionary<string, string>? args = null,
		ItemInstance? item = null,
		Guid? openInventoryId = null )
	{
		return new InventoryResult
		{
			Ok = true,
			MessageKey = messageKey,
			Args = args,
			Item = item,
			OpenInventoryId = openInventoryId
		};
	}

	public static InventoryResult Fail( string errorKey, Dictionary<string, string>? args = null )
	{
		return new InventoryResult
		{
			Ok = false,
			MessageKey = errorKey,
			Args = args
		};
	}
}
