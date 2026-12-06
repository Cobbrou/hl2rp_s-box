using Nexus.Commands;

namespace Nexus.Tests;

[TestClass]
public class DurationParserTests
{
	[TestMethod]
	[DataRow( "0" )]
	[DataRow( "perm" )]
	[DataRow( "PERMANENT" )]
	public void PermanentKeywords( string text )
	{
		Assert.IsTrue( DurationParser.TryParse( text, out var duration ) );
		Assert.IsNull( duration );
	}

	[TestMethod]
	public void BareNumberIsMinutes()
	{
		Assert.IsTrue( DurationParser.TryParse( "45", out var duration ) );
		Assert.AreEqual( TimeSpan.FromMinutes( 45 ), duration );
	}

	[TestMethod]
	[DataRow( "30m", 30 * 60 )]
	[DataRow( "12h", 12 * 3600 )]
	[DataRow( "7d", 7 * 86400 )]
	[DataRow( "2j", 2 * 86400 )]
	[DataRow( "1w", 7 * 86400 )]
	[DataRow( "1d12h", 36 * 3600 )]
	[DataRow( " 1H30M ", 90 * 60 )]
	public void UnitsAndChains( string text, int seconds )
	{
		Assert.IsTrue( DurationParser.TryParse( text, out var duration ) );
		Assert.AreEqual( TimeSpan.FromSeconds( seconds ), duration );
	}

	[TestMethod]
	[DataRow( null )]
	[DataRow( "" )]
	[DataRow( "   " )]
	[DataRow( "abc" )]
	[DataRow( "10x" )]
	[DataRow( "h" )]
	[DataRow( "10" + "d5" )]
	[DataRow( "-5m" )]
	[DataRow( "11y" )]
	[DataRow( "99999999999999999999d" )]
	public void RejectsInvalidOrTooLong( string text )
	{
		Assert.IsFalse( DurationParser.TryParse( text, out _ ) );
	}

	[TestMethod]
	public void FormatRoundTrips()
	{
		foreach ( var value in new[] { TimeSpan.FromMinutes( 5 ), TimeSpan.FromHours( 36 ), TimeSpan.FromDays( 14 ) + TimeSpan.FromMinutes( 3 ) } )
		{
			var text = DurationParser.Format( value );
			Assert.IsTrue( DurationParser.TryParse( text, out var parsed ), text );
			Assert.AreEqual( value, parsed, text );
		}

		Assert.AreEqual( "perm", DurationParser.Format( null ) );
		Assert.AreEqual( "1d12h", DurationParser.Format( TimeSpan.FromHours( 36 ) ) );
	}
}
