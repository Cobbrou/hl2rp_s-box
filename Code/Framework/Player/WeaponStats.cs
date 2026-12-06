#nullable enable

using System;
using System.Globalization;
using Nexus.Items;

namespace Nexus.Player;

/// <summary>
/// Typed, read-only view of a weapon's <see cref="ItemDefinition.BehaviorParams"/> (docs/06-modele-donnees.md §4).
/// Read the same way by the host (rules) and by clients (prediction, visuals), so both agree. Weapons stay content:
/// no class per weapon, only parameters in the <c>.item</c> file.
/// </summary>
public sealed class WeaponStats
{
	public const float DefaultMeleeRange = 80f;
	public const float DefaultFireRange = 4000f;
	public const float DefaultDamage = 20f;

	/// <summary>
	/// Rounds per magazine; 0 for melee weapons (they never use ammo).
	/// </summary>
	public int ClipSize { get; init; }

	public bool IsMelee => ClipSize <= 0;

	public string AmmoType { get; init; } = "";

	public float Damage { get; init; } = DefaultDamage;

	/// <summary>
	/// Minimum seconds between two attacks.
	/// </summary>
	public float FireInterval { get; init; } = 0.25f;

	/// <summary>
	/// Reach of a swing or a shot, in world units.
	/// </summary>
	public float Range { get; init; } = DefaultFireRange;

	/// <summary>
	/// Half-angle of the random cone shots leave in, in degrees (0 = perfectly accurate).
	/// </summary>
	public float Spread { get; init; }

	/// <summary>
	/// Seconds a reload keeps the weapon from firing.
	/// </summary>
	public float ReloadSeconds { get; init; } = 1.5f;

	/// <summary>
	/// Secondary attack (right click) while raised: empty, or <c>shove</c> (push without damage).
	/// </summary>
	public string Secondary { get; init; } = "";

	/// <summary>
	/// Speed given to a shoved player, in units per second.
	/// </summary>
	public float ShoveForce { get; init; } = 320f;

	/// <summary>
	/// Seconds between two shoves.
	/// </summary>
	public float ShoveInterval { get; init; } = 1f;

	public string ViewModel { get; init; } = "";
	public string ViewGraph { get; init; } = "";
	public string WorldModel { get; init; } = "";

	/// <summary>
	/// Body group mask of the view model and of the world model (which optional parts are drawn); null keeps the model's default.
	/// </summary>
	public ulong? ViewBodyGroups { get; init; }

	/// <inheritdoc cref="ViewBodyGroups"/>
	public ulong? WorldBodyGroups { get; init; }

	/// <summary>
	/// Tint of the first-person and world weapon models (white = untouched). Lets one placeholder model stand for another weapon.
	/// </summary>
	public Color ModelTint { get; init; } = Color.White;

	public string FireSound { get; init; } = "";
	public string HitSound { get; init; } = "";
	public string DryFireSound { get; init; } = "";
	public string RaiseSound { get; init; } = "";

	/// <summary>
	/// Sounds played during a reload, each at a delay in seconds from its start.
	/// </summary>
	public IReadOnlyList<(float Seconds, string Sound)> ReloadSounds { get; init; } = Array.Empty<(float, string)>();

	public bool CanShove => string.Equals( Secondary, "shove", StringComparison.OrdinalIgnoreCase );

	/// <summary>
	/// Read the weapon parameters of <paramref name="definition"/>. Missing values fall back to sane defaults.
	/// </summary>
	public static WeaponStats From( ItemDefinition definition )
	{
		var clipSize = Math.Max( 0, definition.GetIntParam( "clipSize" ) );
		var melee = clipSize <= 0;

		return new WeaponStats
		{
			ClipSize = clipSize,
			AmmoType = definition.GetParam( "ammoType" ) ?? "",
			Damage = MathF.Max( 0f, definition.GetFloatParam( "damage", DefaultDamage ) ),
			FireInterval = Math.Clamp( definition.GetFloatParam( "fireInterval", melee ? 0.6f : 0.25f ), 0.05f, 10f ),
			Range = Math.Clamp( definition.GetFloatParam( "range", melee ? DefaultMeleeRange : DefaultFireRange ), 16f, 8000f ),
			Spread = Math.Clamp( definition.GetFloatParam( "spread" ), 0f, 30f ),
			ReloadSeconds = Math.Clamp( definition.GetFloatParam( "reloadSeconds", 1.5f ), 0.1f, 10f ),
			Secondary = definition.GetParam( "secondary" ) ?? "",
			ShoveForce = Math.Clamp( definition.GetFloatParam( "shoveForce", 320f ), 0f, 600f ),
			ShoveInterval = Math.Clamp( definition.GetFloatParam( "shoveInterval", 1f ), 0.2f, 10f ),
			ViewModel = definition.GetParam( "viewModel" ) ?? "",
			ViewGraph = definition.GetParam( "viewGraph" ) ?? "",
			WorldModel = definition.GetParam( "worldModel" ) ?? "",
			ViewBodyGroups = ulong.TryParse( definition.GetParam( "viewBodyGroups" ), out var viewGroups ) ? viewGroups : null,
			WorldBodyGroups = ulong.TryParse( definition.GetParam( "worldBodyGroups" ), out var worldGroups ) ? worldGroups : null,
			ModelTint = ParseColor( definition.GetParam( "modelTint" ) ) ?? Color.White,
			FireSound = definition.GetParam( "fireSound" ) ?? "",
			HitSound = definition.GetParam( "hitSound" ) ?? "",
			DryFireSound = definition.GetParam( "dryFireSound" ) ?? "",
			RaiseSound = definition.GetParam( "raiseSound" ) ?? "",
			ReloadSounds = ParseTimedSounds( definition.GetParam( "reloadSounds" ) )
		};
	}

	/// <summary>
	/// Parse <c>"0:path/a.sound;0.6:path/b.sound"</c> into (delay, sound) pairs sorted by delay. Malformed entries are skipped.
	/// </summary>
	public static IReadOnlyList<(float Seconds, string Sound)> ParseTimedSounds( string? raw )
	{
		var result = new List<(float, string)>();
		if ( string.IsNullOrWhiteSpace( raw ) )
			return result;

		foreach ( var entry in raw.Split( ';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) )
		{
			var colon = entry.IndexOf( ':' );
			if ( colon <= 0 || colon == entry.Length - 1 )
				continue;

			if ( !float.TryParse( entry[..colon], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds ) || seconds < 0f )
				continue;

			result.Add( (seconds, entry[(colon + 1)..].Trim()) );
		}

		result.Sort( ( a, b ) => a.Item1.CompareTo( b.Item1 ) );
		return result;
	}

	/// <summary>
	/// Parse <c>"r,g,b"</c> or <c>"r,g,b,a"</c> with components between 0 and 1. Returns null if malformed.
	/// </summary>
	public static Color? ParseColor( string? raw )
	{
		if ( string.IsNullOrWhiteSpace( raw ) )
			return null;

		var parts = raw.Split( ',', StringSplitOptions.TrimEntries );
		if ( parts.Length is < 3 or > 4 )
			return null;

		var values = new float[4] { 1f, 1f, 1f, 1f };
		for ( var i = 0; i < parts.Length; i++ )
		{
			if ( !float.TryParse( parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i] ) )
				return null;
		}

		return new Color( values[0], values[1], values[2], values[3] );
	}
}
