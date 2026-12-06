namespace Nexus.Tests;

[TestClass]
public class ContentIdTests
{
	[TestMethod]
	[DataRow( "hl2.citizen" )]
	[DataRow( "hl2.cp_baton" )]
	[DataRow( "nexus.test_box" )]
	[DataRow( "a.b.c" )]
	public void AcceptsStableIds( string id )
	{
		Assert.IsTrue( ContentId.IsValid( id ) );
	}

	[TestMethod]
	[DataRow( null )]
	[DataRow( "" )]
	[DataRow( "citizen" )]
	[DataRow( "HL2.Citizen" )]
	[DataRow( "hl2..water" )]
	[DataRow( "hl2.water." )]
	[DataRow( "hl2.water bottle" )]
	public void RejectsMalformedIds( string id )
	{
		Assert.IsFalse( ContentId.IsValid( id ) );
	}

	[TestMethod]
	public void LocalIdsHaveNoNamespace()
	{
		Assert.IsTrue( ContentId.IsValidLocal( "i4" ) );
		Assert.IsFalse( ContentId.IsValidLocal( "hl2.i4" ) );
		Assert.IsFalse( ContentId.IsValidLocal( "" ) );
	}
}
