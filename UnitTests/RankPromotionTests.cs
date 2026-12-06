using Nexus.Factions;

namespace Nexus.Tests;

[TestClass]
public class RankPromotionTests
{
	// Same shape as hl2.cp: rct(0) … i1(5), ofc(6), dvl(8, promotes up to 5), sec(9, up to 8).
	static readonly List<RankDefinition> Ranks = new()
	{
		new() { Id = "rct", Order = 0 },
		new() { Id = "i5", Order = 1 },
		new() { Id = "i1", Order = 5 },
		new() { Id = "ofc", Order = 6 },
		new() { Id = "dvl", Order = 8, CanPromoteUpToOrder = 5 },
		new() { Id = "sec", Order = 9, CanPromoteUpToOrder = 8 }
	};

	static string Outcome( string issuer, string target, bool promote )
	{
		var change = RankPromotion.Evaluate( Ranks, issuer, target, promote );
		return change.NewRank?.Id ?? change.ErrorKey;
	}

	[TestMethod]
	public void PromotesOneStepWithinAuthority()
	{
		Assert.AreEqual( "i5", Outcome( "dvl", "rct", true ) );
		Assert.AreEqual( "i1", Outcome( "dvl", "i5", true ) );
		Assert.AreEqual( "dvl", Outcome( "sec", "ofc", true ) );
	}

	[TestMethod]
	public void CannotPromoteBeyondAuthority()
	{
		Assert.AreEqual( "err.promote.beyond_authority", Outcome( "dvl", "i1", true ) );
	}

	[TestMethod]
	public void CannotActOnPeersOrSuperiors()
	{
		Assert.AreEqual( "err.promote.not_junior", Outcome( "dvl", "dvl", true ) );
		Assert.AreEqual( "err.promote.not_junior", Outcome( "dvl", "sec", false ) );
	}

	[TestMethod]
	public void RanksWithoutAuthorityCannotPromote()
	{
		Assert.AreEqual( "err.promote.no_authority", Outcome( "ofc", "rct", true ) );
		Assert.AreEqual( "err.promote.no_authority", Outcome( null, "rct", true ) );
	}

	[TestMethod]
	public void DemotesOneStepWithinAuthority()
	{
		Assert.AreEqual( "i5", Outcome( "dvl", "i1", false ) );
		Assert.AreEqual( "err.promote.beyond_authority", Outcome( "dvl", "ofc", false ) );
		Assert.AreEqual( "ofc", Outcome( "sec", "dvl", false ) );
		Assert.AreEqual( "err.promote.bottom", Outcome( "dvl", "rct", false ) );
	}

	[TestMethod]
	public void TargetWithoutRankStartsBelowLowest()
	{
		Assert.AreEqual( "rct", Outcome( "dvl", null, true ) );
		Assert.AreEqual( "err.promote.bottom", Outcome( "dvl", null, false ) );
	}
}
