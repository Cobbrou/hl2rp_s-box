#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Interaction;

namespace Nexus.Economy;

/// <summary>
/// A vendor (NPC or terminal) placed in a map (docs/04-mecaniques.md §5.3).
/// Identified by <see cref="VendorId"/> for stock persistence in <see cref="Persistence.WorldStateRecord"/>
/// and configured by <see cref="DefinitionId"/> (<see cref="VendorDefinition"/>).
/// </summary>
[Title( "World Vendor" ), Category( "Nexus" ), Icon( "storefront" )]
public sealed class WorldVendor : Component, IInteractable
{
	public const string TradeOptionId = "trade";

	/// <summary>
	/// Stable instance ID unique within the map (e.g. <c>plaza_vendor_1</c>). Never rename once persisted.
	/// </summary>
	[Property] public string VendorId { get; set; } = "";

	/// <summary>
	/// Stable <see cref="VendorDefinition.Id"/> defining catalog, prices and restrictions.
	/// </summary>
	[Property] public string DefinitionId { get; set; } = "";

	/// <summary>
	/// Optional override title localization token (falls back to <see cref="VendorDefinition.DisplayName"/>).
	/// </summary>
	[Property] public string DisplayName { get; set; } = "";

	/// <summary>
	/// Maximum world-unit distance from which a player can trade with this vendor.
	/// </summary>
	[Property] public float InteractRange { get; set; } = 140f;

	public string GetInteractionTitle()
	{
		var raw = DisplayName;
		if ( string.IsNullOrEmpty( raw ) )
			raw = NexusServer.Current?.Vendors?.Get( DefinitionId )?.DisplayName ?? "#ui.vendor.default_title";

		var translated = raw.StartsWith( '#' ) ? Language.GetPhrase( raw[1..] ) : raw;
		return string.IsNullOrEmpty( translated ) ? raw : translated;
	}

	public float GetInteractionRange() => InteractRange;

	public IEnumerable<InteractionOption> GetInteractionOptions( PlayerContext ctx )
	{
		yield return new InteractionOption
		{
			Id = TradeOptionId,
			LabelKey = "ui.interact.trade",
			Order = 10
		};
	}

	public Task<string?> ExecuteInteraction( PlayerContext ctx, string optionId )
	{
		if ( !string.Equals( optionId, TradeOptionId, StringComparison.OrdinalIgnoreCase ) )
			return Task.FromResult<string?>( null );

		if ( ctx.Server.VendorService is null )
			return Task.FromResult<string?>( "err.generic" );

		var error = ctx.Server.VendorService.TryOpen( ctx, this );
		return Task.FromResult( error );
	}
}
