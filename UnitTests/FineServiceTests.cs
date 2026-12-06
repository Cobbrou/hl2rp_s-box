using Nexus.HL2.Combine;

namespace Nexus.Tests;

[TestClass]
public class FineServiceTests
{
	static string Check( int amount, string reason, int max = 200, bool self = false, bool cid = true )
	{
		return FineService.Check( amount, reason, max, self, cid )?.Key;
	}

	[TestMethod]
	public void AcceptsAValidFine()
	{
		Assert.IsNull( Check( 50, "Jet de détritus" ) );
		Assert.IsNull( Check( 200, "abc" ) );
	}

	[TestMethod]
	public void RejectsOutOfRangeAmounts()
	{
		Assert.AreEqual( "err.hl2.fine.amount", Check( 0, "Motif" ) );
		Assert.AreEqual( "err.hl2.fine.amount", Check( 201, "Motif" ) );
		Assert.AreEqual( "err.hl2.fine.amount", Check( -5, "Motif" ) );
	}

	[TestMethod]
	public void RequiresAReason()
	{
		Assert.AreEqual( "err.hl2.fine.reason", Check( 10, "ab" ) );
		Assert.AreEqual( "err.hl2.fine.reason", Check( 10, new string( 'x', 201 ) ) );
	}

	[TestMethod]
	public void RulesOutSelfNonCitizensAndDisabledFines()
	{
		Assert.AreEqual( "err.hl2.fine.disabled", Check( 10, "Motif", max: 0 ) );
		Assert.AreEqual( "err.hl2.fine.self", Check( 10, "Motif", self: true ) );
		Assert.AreEqual( "err.hl2.fine.no_cid", Check( 10, "Motif", cid: false ) );
	}
}
