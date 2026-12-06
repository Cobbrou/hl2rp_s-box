#nullable enable

using System;
using Nexus.Doors;
using Nexus.HL2.Identity;

namespace Nexus.HL2.Combine;

/// <summary>
/// Combine electronic lock attached alongside a <see cref="DoorComponent"/> (docs/04-mecaniques.md §4.6).
/// Enforces faction, minimum rank order and CID allow-list rules via <see cref="IDoorHooks"/>, can be locked down
/// by GRID/command (<c>hl2.cp.locks.manage</c>) and forced open with an illegal lockpick tool (triggering a
/// Combine visor tamper alert).
/// </summary>
[Title( "Combine Lock" ), Category( "Nexus HL2" ), Icon( "enhanced_encryption" )]
public sealed class CombineLockComponent : Component
{
	public const string UsePermission = "hl2.cp.locks.use";
	public const string ManagePermission = "hl2.cp.locks.manage";
	public const string AdminPermission = "nexus.admin.doors";
	public const float DefaultBreachResetSeconds = 30f;

	[Property] public List<string> AllowedFactions { get; set; } = new() { "hl2.cp" };
	[Property] public int MinRankOrder { get; set; } = 0;
	[Property] public List<string> AllowedCids { get; set; } = new();
	[Property] public float BreachDurationSeconds { get; set; } = 6f;

	/// <summary>
	/// Optional visual indicator renderer tinted by lock state (cyan = normal, amber = lockdown, red = breached).
	/// </summary>
	[Property] public ModelRenderer? IndicatorRenderer { get; set; }

	[Sync( SyncFlags.FromHost )]
	public bool IsLockdown { get; set; }

	[Sync( SyncFlags.FromHost )]
	public bool IsBreached { get; set; }

	public float BreachedUntil { get; set; }

	protected override void OnUpdate()
	{
		if ( IndicatorRenderer.IsValid() )
		{
			IndicatorRenderer.Tint = IsBreached
				? new Color( 0.95f, 0.25f, 0.22f, 1f )
				: IsLockdown
					? new Color( 0.92f, 0.62f, 0.18f, 1f )
					: new Color( 0.22f, 0.78f, 0.94f, 1f );
		}
	}

	/// <summary>
	/// Host-side evaluation of whether <paramref name="ctx"/> satisfies this Combine lock's rules.
	/// </summary>
	public bool IsAuthorized( PlayerContext ctx )
	{
		if ( !ctx.HasCharacter || ctx.Character is null )
			return false;

		if ( ctx.Has( ManagePermission ) || ctx.Has( AdminPermission ) )
			return true;

		// Faction + minimum rank order check.
		if ( AllowedFactions.Any( f => string.Equals( f, ctx.Character.Faction, StringComparison.OrdinalIgnoreCase ) ) )
		{
			if ( MinRankOrder <= 0 )
				return true;

			var faction = ctx.Server.Factions?.Get( ctx.Character.Faction );
			var rank = faction?.FindRank( ctx.Character.Rank );
			if ( rank is not null && rank.Order >= MinRankOrder )
				return true;
		}

		// Allowed CID list check (requires carrying a matching physical CID card).
		if ( AllowedCids.Count > 0 && ctx.Server.Inventory is not null )
		{
			var cidCard = CidSystem.FindCarriedCid( ctx.Server.Inventory, ctx.Character );
			var cidNum = cidCard?.GetData( "number" );
			if ( !string.IsNullOrEmpty( cidNum ) && AllowedCids.Any( c => string.Equals( c, cidNum, StringComparison.Ordinal ) ) )
				return true;
		}

		return false;
	}
}
