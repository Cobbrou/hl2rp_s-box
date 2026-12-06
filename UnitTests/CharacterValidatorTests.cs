using Nexus.Characters;

namespace Nexus.Tests;

[TestClass]
public class CharacterValidatorTests
{
	static readonly CharacterSettings Rules = new();

	[TestMethod]
	public void NormalizeNameCollapsesWhitespace()
	{
		Assert.AreEqual( "Jean Dupont", CharacterValidator.NormalizeName( "  Jean \n\t Dupont  " ) );
		Assert.AreEqual( "", CharacterValidator.NormalizeName( null ) );
	}

	[TestMethod]
	public void NormalizeTextKeepsAtMostOneBlankLine()
	{
		Assert.AreEqual( "a\n\nb", CharacterValidator.NormalizeText( "a\r\n\r\n\r\n\r\nb" ) );
		Assert.AreEqual( "a b", CharacterValidator.NormalizeText( "a\tb\u0007" ) );
	}

	[TestMethod]
	public void NameKeyIgnoresCaseAndAccents()
	{
		Assert.AreEqual( CharacterValidator.NameKey( "Élodie Brûlé" ), CharacterValidator.NameKey( "elodie  brule" ) );
	}

	[TestMethod]
	[DataRow( "Jean Dupont", null )]
	[DataRow( "Anne-Marie O'Neil", null )]
	[DataRow( "Jo", "err.character.name_length" )]
	[DataRow( "Jean2", "err.character.name_chars" )]
	[DataRow( "-Jean", "err.character.name_chars" )]
	[DataRow( "Jean_Dupont", "err.character.name_chars" )]
	public void CheckName( string name, string expected )
	{
		Assert.AreEqual( expected, CharacterValidator.CheckName( name, Rules ) );
	}

	[TestMethod]
	public void CheckDetailsValidatesRanges()
	{
		var request = new CharacterCreateRequest { Description = new string( 'x', 30 ) };
		Assert.IsNull( CharacterValidator.CheckDetails( request, Rules ) );

		request.Age = 12;
		Assert.AreEqual( "err.character.age", CharacterValidator.CheckDetails( request, Rules ) );

		request.Age = 0;
		request.Description = "short";
		Assert.AreEqual( "err.character.description_length", CharacterValidator.CheckDetails( request, Rules ) );
	}

	[TestMethod]
	public void ExcerptCutsWithEllipsis()
	{
		Assert.AreEqual( "abc", CharacterValidator.Excerpt( "abc", 5 ) );
		Assert.AreEqual( "abcde…", CharacterValidator.Excerpt( "abcdefgh", 5 ) );
	}
}
