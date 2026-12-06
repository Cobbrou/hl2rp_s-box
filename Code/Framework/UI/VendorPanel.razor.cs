#nullable enable

using System;
using Nexus.Characters;
using Nexus.Economy;
using Nexus.Items;
using Sandbox.UI;

namespace Nexus.UI;

/// <summary>
/// Vendor trade UI (docs/07-ui-ux.md §1, "Panneau vendeur"): Buy and Sell tabs showing prices,
/// live stock and the player's token balance. All mutations go to the host via <see cref="VendorNet"/>.
/// </summary>
[Title( "Vendor Panel" ), Category( "Nexus" ), Icon( "storefront" )]
public sealed partial class VendorPanel
{
	public static bool IsAnyOpen => Game.ActiveScene?.Get<VendorPanel>()?.IsOpen ?? false;

	VendorClient? Client => VendorClient.Current;
	VendorSnapshot? Vendor => Client?.ActiveVendor;
	WalletClient? Wallet => WalletClient.Current;
	ItemRegistry? Items => NexusServer.Current?.Items;

	bool Visible => CharacterClient.Current is { InMenu: false };
	bool IsOpen => Visible && Vendor is not null;

	int ActiveTab { get; set; }
	int WalletBalance => Wallet?.Balance ?? 0;

	string WalletBalanceLabel => Language.GetPhrase( "ui.economy.balance", new Dictionary<string, object>
	{
		["Amount"] = WalletBalance.ToString()
	} );

	List<VendorOfferSnapshot> BuyOffers => Vendor?.Offers.Where( o => o.BuyPrice > 0 ).ToList() ?? new();

	protected override void OnUpdate()
	{
		if ( !IsOpen )
		{
			ActiveTab = 0;
			return;
		}

		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			Close();
		}
	}

	void Close()
	{
		VendorNet.RequestClose();
	}

	void StopPropagation( PanelEvent e )
	{
		e.StopPropagation();
	}

	void Buy( string itemId )
	{
		if ( Vendor is null )
			return;

		VendorNet.RequestBuy( Vendor.VendorId, itemId, 1 );
	}

	void Sell( Guid instanceId )
	{
		if ( Vendor is null )
			return;

		VendorNet.RequestSell( Vendor.VendorId, instanceId.ToString() );
	}

	string GetItemName( string itemId )
	{
		var def = Items?.Get( itemId );
		return def is not null ? TranslateToken( def.DisplayName ) : itemId;
	}

	string GetItemDescription( string itemId )
	{
		var def = Items?.Get( itemId );
		return def is not null ? TranslateToken( def.Description ) : "";
	}

	string GetStockLabel( VendorOfferSnapshot offer )
	{
		if ( offer.MaxStock < 0 )
			return Language.GetPhrase( "ui.vendor.stock_unlimited" );

		return Language.GetPhrase( "ui.vendor.stock_count", new Dictionary<string, object>
		{
			["Stock"] = offer.Stock.ToString(),
			["Max"] = offer.MaxStock.ToString()
		} );
	}

	string FormatPrice( int price )
	{
		return Language.GetPhrase( "ui.economy.balance", new Dictionary<string, object>
		{
			["Amount"] = price.ToString()
		} );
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

	protected override int BuildHash()
	{
		return HashCode.Combine(
			Visible,
			IsOpen,
			ActiveTab,
			Client?.Version ?? -1,
			Wallet?.Version ?? -1
		);
	}
}
