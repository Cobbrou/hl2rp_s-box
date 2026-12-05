#nullable enable

using System;

namespace Nexus.Items;

/// <summary>
/// Outcome of executing an <see cref="ItemBehavior"/> action on the host.
/// </summary>
public sealed class ItemActionResult
{
	public bool Ok { get; private init; }
	public string? MessageKey { get; private init; }
	public Dictionary<string, string>? Args { get; private init; }

	/// <summary>
	/// Decrement quantity by 1 (and delete the instance if it reaches 0).
	/// </summary>
	public bool Consumed { get; private init; }

	/// <summary>
	/// Instance data or owning inventory changed and should be saved and replicated.
	/// </summary>
	public bool Modified { get; private init; }

	/// <summary>
	/// Optional nested inventory to open for the caller (used by <c>Container</c>).
	/// </summary>
	public Guid? OpenInventoryId { get; private init; }

	public static ItemActionResult Success(
		string? messageKey = null,
		Dictionary<string, string>? args = null,
		bool consumed = false,
		bool modified = true,
		Guid? openInventoryId = null )
	{
		return new ItemActionResult
		{
			Ok = true,
			MessageKey = messageKey,
			Args = args,
			Consumed = consumed,
			Modified = modified,
			OpenInventoryId = openInventoryId
		};
	}

	public static ItemActionResult Fail( string errorKey, Dictionary<string, string>? args = null )
	{
		return new ItemActionResult
		{
			Ok = false,
			MessageKey = errorKey,
			Args = args
		};
	}
}
