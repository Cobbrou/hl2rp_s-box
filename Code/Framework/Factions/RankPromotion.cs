#nullable enable

using System;

namespace Nexus.Factions;

/// <summary>
/// In-character promotions and demotions (docs/03-factions-classes.md §1). Authority comes from data only:
/// <see cref="RankDefinition.CanPromoteUpToOrder"/> of the issuer's rank, never from rank names. Pure functions only;
/// the caller checks that both characters belong to the same faction and are different people.
/// </summary>
public static class RankPromotion
{
	/// <summary>
	/// Rank the target moves to, one step up (<paramref name="promote"/>) or down. Rules:
	/// the issuer's rank must allow promotions; the target must be strictly junior to the issuer;
	/// a promotion may not go above <c>CanPromoteUpToOrder</c>; a demotion only applies to a target whose
	/// current rank is within that authority. A target without a rank counts as below the lowest rank.
	/// </summary>
	public static RankChange Evaluate( IReadOnlyList<RankDefinition> ranks, string? issuerRankId, string? targetRankId, bool promote )
	{
		var issuer = Find( ranks, issuerRankId );
		if ( issuer is null || issuer.CanPromoteUpToOrder < 0 )
			return RankChange.Fail( "err.promote.no_authority" );

		var target = Find( ranks, targetRankId );
		var targetOrder = target?.Order ?? int.MinValue;
		if ( targetOrder >= issuer.Order )
			return RankChange.Fail( "err.promote.not_junior" );

		if ( promote )
		{
			var next = ranks.Where( r => r.Order > targetOrder ).OrderBy( r => r.Order ).FirstOrDefault();
			if ( next is null )
				return RankChange.Fail( "err.promote.top" );

			return next.Order > issuer.CanPromoteUpToOrder || next.Order >= issuer.Order
				? RankChange.Fail( "err.promote.beyond_authority" )
				: RankChange.To( next );
		}

		if ( target is null )
			return RankChange.Fail( "err.promote.bottom" );

		if ( target.Order > issuer.CanPromoteUpToOrder )
			return RankChange.Fail( "err.promote.beyond_authority" );

		var previous = ranks.Where( r => r.Order < targetOrder ).OrderByDescending( r => r.Order ).FirstOrDefault();
		return previous is null ? RankChange.Fail( "err.promote.bottom" ) : RankChange.To( previous );
	}

	static RankDefinition? Find( IReadOnlyList<RankDefinition> ranks, string? id )
	{
		return string.IsNullOrEmpty( id ) ? null : ranks.FirstOrDefault( r => string.Equals( r.Id, id, StringComparison.OrdinalIgnoreCase ) );
	}
}
