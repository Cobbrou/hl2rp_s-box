using Nexus.Commands;

namespace Nexus.Tests;

[TestClass]
public class CommandParserTests
{
	[TestMethod]
	public void SplitsOnWhitespace()
	{
		CollectionAssert.AreEqual( new[] { "kick", "Bob", "spam" }, CommandParser.Tokenize( "  kick   Bob\tspam " ) );
	}

	[TestMethod]
	public void QuotesGroupWords()
	{
		CollectionAssert.AreEqual( new[] { "kick", "Bob Smith", "no reason" }, CommandParser.Tokenize( "kick \"Bob Smith\" \"no reason\"" ) );
	}

	[TestMethod]
	public void EmptyQuotesGiveEmptyToken()
	{
		CollectionAssert.AreEqual( new[] { "chardesc", "" }, CommandParser.Tokenize( "chardesc \"\"" ) );
	}

	[TestMethod]
	public void JoinRoundTrips()
	{
		var tokens = new List<string> { "ban", "Bob Smith", "7d", "", "repeat offender" };
		CollectionAssert.AreEqual( tokens, CommandParser.Tokenize( CommandParser.Join( tokens ) ) );
	}
}
