#nullable enable

using System;
using System.Text.Json;

namespace Nexus.Interaction;

/// <summary>
/// Client-side state for the contextual interaction menu, active progress bar and inspect card.
/// Updated only by host RPCs (<see cref="InteractionNet"/>). Added to NexusServer on every machine.
/// </summary>
[Title( "Interaction Client" ), Category( "Nexus" ), Icon( "touch_app" )]
public sealed class InteractionClient : Component
{
	public static InteractionClient? Current => Game.ActiveScene?.Get<InteractionClient>();

	public InteractionMenuSnapshot? Menu { get; private set; }
	public ProgressBarState? Progress { get; private set; }
	public float ProgressStartedAt { get; private set; }
	public InteractionInspectSnapshot? Inspect { get; private set; }

	public int Version { get; private set; }

	internal void ApplyMenu( string json )
	{
		try
		{
			Menu = JsonSerializer.Deserialize<InteractionMenuSnapshot>( json );
			Inspect = null;
			Version++;
		}
		catch ( JsonException e )
		{
			Log.Warning( $"[Nexus] Bad interaction menu from host: {e.Message}" );
		}
	}

	internal void ApplyCloseMenu()
	{
		if ( Menu is null )
			return;

		Menu = null;
		Version++;
	}

	internal void ApplyProgress( string json )
	{
		try
		{
			var state = JsonSerializer.Deserialize<ProgressBarState>( json );
			if ( state is null || !state.Active )
			{
				Progress = null;
			}
			else
			{
				Progress = state;
				ProgressStartedAt = RealTime.Now;
				Menu = null;
			}
			Version++;
		}
		catch ( JsonException e )
		{
			Log.Warning( $"[Nexus] Bad progress state from host: {e.Message}" );
		}
	}

	internal void ApplyInspect( string json )
	{
		try
		{
			Inspect = JsonSerializer.Deserialize<InteractionInspectSnapshot>( json );
			Menu = null;
			Version++;
		}
		catch ( JsonException e )
		{
			Log.Warning( $"[Nexus] Bad inspect payload from host: {e.Message}" );
		}
	}

	public void DismissMenu()
	{
		if ( Menu is null )
			return;

		Menu = null;
		Version++;
	}

	public void DismissInspect()
	{
		if ( Inspect is null )
			return;

		Inspect = null;
		Version++;
	}

	public void ClearAll()
	{
		Menu = null;
		Progress = null;
		Inspect = null;
		Version++;
	}
}
