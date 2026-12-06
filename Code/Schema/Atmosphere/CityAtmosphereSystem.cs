#nullable enable

using System;
using Nexus.Characters;
using Nexus.HL2.Combine;
using Nexus.UI;

namespace Nexus.HL2.Atmosphere;

/// <summary>
/// Client-side dynamic Half-Life 2 visual atmosphere (docs/02-lore-setting.md §3 &amp; §5).
/// Automatically spawns a local (<see cref="NetworkMode.Never"/>) post-processing and fog controller
/// that delivers a cold, desaturated Eastern-European palette and smoothly shifts mood in response to
/// the city <see cref="AlertLevel"/>, character menu state, and critical injuries.
/// </summary>
public sealed class CityAtmosphereSystem : GameObjectSystem<CityAtmosphereSystem>
{
	public const string ObjectName = "Nexus HL2 Atmosphere";

	GameObject? container;
	ColorAdjustments? grading;
	Vignette? vignette;
	FilmGrain? grain;
	DepthOfField? dof;
	Fog? fog;

	public CityAtmosphereSystem( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 5, OnUpdate, "CityAtmosphereSystem" );
	}

	void OnUpdate()
	{
		if ( Application.IsDedicatedServer )
			return;

		if ( Scene.Get<NexusServer>() is null )
			return;

		EnsureCreated();
		if ( grading is null || vignette is null || grain is null || dof is null || fog is null )
			return;

		var enabled = UiPreferences.Current?.PostProcessingEnabled ?? true;
		var inMenu = CharacterClient.Current is null || CharacterClient.Current.InMenu;
		var alert = AlertClient.Current?.Level ?? AlertLevel.CivilStability;
		var health = CharacterClient.Current?.Health ?? 100f;
		var hasVisor = !inMenu && CombineHudClient.Current?.Snapshot is { Enabled: true };

		grading.Enabled = enabled;
		vignette.Enabled = enabled;
		grain.Enabled = enabled;
		dof.Enabled = enabled && inMenu;
		fog.Enabled = true;

		// Target parameters per socio-stability level.
		var (sat, contrast, brightness, vigIntensity, vigColor, grainInt, fogColor, fogEnd) = alert switch
		{
			AlertLevel.Unrest => (
				0.66f, 1.08f, 0.94f,
				0.26f, new Color( 0.04f, 0.06f, 0.08f ),
				0.055f,
				new Color( 0.34f, 0.39f, 0.43f ), 2400f
			),
			AlertLevel.Curfew => (
				0.56f, 1.11f, 0.90f,
				0.32f, new Color( 0.05f, 0.07f, 0.11f ),
				0.07f,
				new Color( 0.25f, 0.30f, 0.36f ), 2000f
			),
			AlertLevel.JudgmentWaiver => (
				0.48f, 1.14f, 0.88f,
				0.38f, new Color( 0.22f, 0.04f, 0.04f ),
				0.095f,
				new Color( 0.28f, 0.24f, 0.25f ), 1750f
			),
			AlertLevel.AutonomousJudgment => (
				0.40f, 1.17f, 0.85f,
				0.44f, new Color( 0.30f, 0.03f, 0.05f ),
				0.12f,
				new Color( 0.26f, 0.18f, 0.20f ), 1500f
			),
			_ => (
				0.74f, 1.06f, 0.96f,
				0.22f, new Color( 0.03f, 0.04f, 0.05f ),
				0.04f,
				new Color( 0.40f, 0.44f, 0.47f ), 2800f
			)
		};

		// Slight cool optical boost when wearing the CP visor.
		if ( hasVisor )
		{
			vigColor = Color.Lerp( vigColor, new Color( 0.03f, 0.16f, 0.22f ), 0.35f );
			contrast += 0.03f;
		}

		// Injury desaturation and pulsing dark-red edge tension when wounded.
		if ( !inMenu && health < 55f )
		{
			var woundFactor = Math.Clamp( (55f - health) / 55f, 0f, 1f );
			sat = MathF.Max( 0.25f, sat - woundFactor * 0.32f );
			vigIntensity = MathF.Min( 0.62f, vigIntensity + woundFactor * 0.22f );
			vigColor = Color.Lerp( vigColor, new Color( 0.38f, 0.02f, 0.02f ), woundFactor * 0.65f );
			grainInt += woundFactor * 0.06f;
		}

		// Character menu softens focus slightly so the left glass panel pops cleanly.
		if ( inMenu )
		{
			vigIntensity = MathF.Max( vigIntensity, 0.34f );
			dof.BlurSize = 4.5f;
			dof.FocalDistance = 120f;
			dof.FocusRange = 360f;
			dof.BackBlur = true;
			dof.FrontBlur = false;
		}

		var dt = MathF.Min( 1f, Time.Delta * 1.8f );
		grading.Blend = 1f;
		grading.Saturation = MathX.Lerp( grading.Saturation, sat, dt );
		grading.Contrast = MathX.Lerp( grading.Contrast, contrast, dt );
		grading.Brightness = MathX.Lerp( grading.Brightness, brightness, dt );
		grading.HueRotate = MathX.Lerp( grading.HueRotate, -4f, dt );

		vignette.Intensity = MathX.Lerp( vignette.Intensity, vigIntensity, dt );
		vignette.Smoothness = 0.55f;
		vignette.Roundness = 0.85f;
		vignette.Color = Color.Lerp( vignette.Color, vigColor, dt );

		grain.Intensity = MathX.Lerp( grain.Intensity, grainInt, dt );
		grain.Response = 0.75f;

		fog.FogEnabled = true;
		fog.DistanceEnabled = true;
		fog.HeightEnabled = false;
		fog.Color = Color.Lerp( fog.Color, fogColor, dt );
		fog.DistanceRange = new Vector2( 160f, MathX.Lerp( fog.DistanceRange.y, fogEnd, dt ) );
		fog.MaximumOpacity = 0.52f;
		fog.FalloffExponent = 1.35f;
	}

	void EnsureCreated()
	{
		if ( container is not null && container.IsValid() )
			return;

		container = Scene.CreateObject();
		container.Name = ObjectName;
		container.NetworkMode = NetworkMode.Never;

		grading = container.AddComponent<ColorAdjustments>();
		grading.Blend = 1f;
		grading.Saturation = 0.74f;
		grading.Contrast = 1.06f;
		grading.Brightness = 0.96f;

		vignette = container.AddComponent<Vignette>();
		vignette.Intensity = 0.22f;
		vignette.Smoothness = 0.55f;
		vignette.Roundness = 0.85f;
		vignette.Color = new Color( 0.03f, 0.04f, 0.05f );

		grain = container.AddComponent<FilmGrain>();
		grain.Intensity = 0.04f;
		grain.Response = 0.75f;

		dof = container.AddComponent<DepthOfField>();
		dof.Enabled = false;

		fog = container.AddComponent<Fog>();
		fog.FogEnabled = true;
		fog.DistanceEnabled = true;
		fog.DistanceRange = new Vector2( 160f, 2800f );
		fog.Color = new Color( 0.40f, 0.44f, 0.47f );
		fog.MaximumOpacity = 0.52f;

		container.AddComponent<CitySoundscape>();
	}
}
