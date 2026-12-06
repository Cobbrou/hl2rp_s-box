#nullable enable

using System;

namespace Nexus.UI;

/// <summary>
/// Client-local UI and atmosphere preferences (docs/07-ui-ux.md §4), persisted via <see cref="Game.Cookies"/>.
/// Lives on the local <c>Nexus UI</c> object so no mutable static state is kept across hotloads.
/// </summary>
[Title( "UI Preferences" ), Category( "Nexus" ), Icon( "tune" )]
public sealed class UiPreferences : Component
{
	public static UiPreferences? Current => Game.ActiveScene?.Get<UiPreferences>();

	const string KeyChatSize = "nexus.ui.chat_font_size";
	const string KeyHighContrast = "nexus.ui.high_contrast";
	const string KeyAmbientVolume = "nexus.ui.ambient_volume";
	const string KeyPostProcess = "nexus.ui.post_process";
	const string KeyCrosshair = "nexus.ui.show_crosshair";
	const string KeyViewBob = "nexus.ui.view_bob";

	public int ChatFontSize { get; private set; } = 15;
	public bool HighContrast { get; private set; }
	public float AmbientVolume { get; private set; } = 0.45f;
	public bool PostProcessingEnabled { get; private set; } = true;
	public bool ShowCrosshair { get; private set; } = true;

	/// <summary>
	/// Head bob while walking in first person (some players get motion sick).
	/// </summary>
	public bool ViewBob { get; private set; } = true;

	/// <summary>
	/// Incremented whenever any preference changes, for Razor <c>BuildHash</c>.
	/// </summary>
	public int Version { get; private set; }

	protected override void OnAwake()
	{
		if ( Application.IsDedicatedServer )
			return;

		Load();
	}

	void Load()
	{
		try
		{
			ChatFontSize = Math.Clamp( Game.Cookies.Get( KeyChatSize, 15 ), 12, 20 );
			HighContrast = Game.Cookies.Get( KeyHighContrast, false );
			AmbientVolume = Math.Clamp( Game.Cookies.Get( KeyAmbientVolume, 0.45f ), 0f, 1f );
			PostProcessingEnabled = Game.Cookies.Get( KeyPostProcess, true );
			ShowCrosshair = Game.Cookies.Get( KeyCrosshair, true );
			ViewBob = Game.Cookies.Get( KeyViewBob, true );
			Version++;
		}
		catch ( Exception )
		{
			// Keep safe defaults if cookies are unavailable.
		}
	}

	public void SetChatFontSize( int size )
	{
		size = Math.Clamp( size, 12, 20 );
		if ( ChatFontSize == size )
			return;

		ChatFontSize = size;
		Save( KeyChatSize, size );
	}

	public void SetHighContrast( bool enabled )
	{
		if ( HighContrast == enabled )
			return;

		HighContrast = enabled;
		Save( KeyHighContrast, enabled );
	}

	public void SetAmbientVolume( float volume )
	{
		volume = MathF.Round( Math.Clamp( volume, 0f, 1f ) * 100f ) / 100f;
		if ( MathF.Abs( AmbientVolume - volume ) < 0.005f )
			return;

		AmbientVolume = volume;
		Save( KeyAmbientVolume, volume );
	}

	public void SetPostProcessingEnabled( bool enabled )
	{
		if ( PostProcessingEnabled == enabled )
			return;

		PostProcessingEnabled = enabled;
		Save( KeyPostProcess, enabled );
	}

	public void SetShowCrosshair( bool enabled )
	{
		if ( ShowCrosshair == enabled )
			return;

		ShowCrosshair = enabled;
		Save( KeyCrosshair, enabled );
	}

	public void SetViewBob( bool enabled )
	{
		if ( ViewBob == enabled )
			return;

		ViewBob = enabled;
		Save( KeyViewBob, enabled );
	}

	void Save<T>( string key, T value )
	{
		Version++;
		try
		{
			Game.Cookies.Set( key, value );
		}
		catch ( Exception )
		{
			// Ignore cookie storage failures on restricted environments.
		}
	}
}
