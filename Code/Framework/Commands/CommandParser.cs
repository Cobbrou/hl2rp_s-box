#nullable enable

using System.Text;

namespace Nexus.Commands;

/// <summary>
/// Splits a command line into tokens. Double quotes group words: <c>/kick "Bob Smith" spam</c>. Pure functions only.
/// </summary>
public static class CommandParser
{
	public static List<string> Tokenize( string line )
	{
		var tokens = new List<string>();
		var current = new StringBuilder();
		var inQuotes = false;
		var hasToken = false;

		foreach ( var c in line )
		{
			if ( c == '"' )
			{
				inQuotes = !inQuotes;
				hasToken = true;
				continue;
			}

			if ( char.IsWhiteSpace( c ) && !inQuotes )
			{
				if ( hasToken )
				{
					tokens.Add( current.ToString() );
					current.Clear();
					hasToken = false;
				}
				continue;
			}

			current.Append( c );
			hasToken = true;
		}

		if ( hasToken )
			tokens.Add( current.ToString() );

		return tokens;
	}

	/// <summary>
	/// Turn tokens back into a line that <see cref="Tokenize"/> reads the same way.
	/// </summary>
	public static string Join( IEnumerable<string> tokens )
	{
		return string.Join( " ", tokens.Select( t => t.Length == 0 || t.Any( char.IsWhiteSpace ) ? $"\"{t}\"" : t ) );
	}
}
