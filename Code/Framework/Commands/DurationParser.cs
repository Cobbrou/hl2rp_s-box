#nullable enable

using System;
using System.Globalization;
using System.Text;

namespace Nexus.Commands;

/// <summary>
/// Reads and writes ban-style durations (docs/08-administration.md §3). Pure functions only.
/// <c>0</c> or <c>perm</c> = permanent; a bare number is minutes; otherwise number + unit, chainable:
/// <c>30m</c>, <c>12h</c>, <c>7d</c>, <c>2w</c>, <c>1y</c>, <c>1d12h</c>.
/// </summary>
public static class DurationParser
{
	/// <summary>
	/// Longest finite duration accepted. Anything longer should be a permanent ban.
	/// </summary>
	public static readonly TimeSpan Max = TimeSpan.FromDays( 3650 );

	/// <summary>
	/// False if <paramref name="text"/> is not a valid duration. On success, <paramref name="duration"/> is
	/// null for a permanent duration.
	/// </summary>
	public static bool TryParse( string? text, out TimeSpan? duration )
	{
		duration = null;
		if ( string.IsNullOrWhiteSpace( text ) )
			return false;

		text = text.Trim().ToLowerInvariant();
		if ( text is "0" or "perm" or "permanent" )
			return true;

		// Bare number: minutes.
		if ( long.TryParse( text, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes ) )
			return Accept( TimeSpan.FromMinutes( Math.Min( minutes, (long)Max.TotalMinutes + 1 ) ), out duration );

		var total = TimeSpan.Zero;
		var i = 0;
		while ( i < text.Length )
		{
			var start = i;
			while ( i < text.Length && char.IsAsciiDigit( text[i] ) )
				i++;

			if ( i == start || i == text.Length )
				return false;

			if ( !long.TryParse( text.AsSpan( start, i - start ), NumberStyles.None, CultureInfo.InvariantCulture, out var amount ) )
				return false;

			var unitStart = i;
			while ( i < text.Length && char.IsAsciiLetter( text[i] ) )
				i++;

			var unit = Unit( text[unitStart..i] );
			if ( unit is null )
				return false;

			// Saturate rather than overflow: the total is checked against Max below.
			var days = Math.Min( amount * unit.Value.TotalDays, Max.TotalDays + 1 );
			total += TimeSpan.FromDays( days );
			if ( total > Max )
				return false;
		}

		return Accept( total, out duration );
	}

	static bool Accept( TimeSpan value, out TimeSpan? duration )
	{
		duration = value;
		return value > TimeSpan.Zero && value <= Max;
	}

	static TimeSpan? Unit( string unit ) => unit switch
	{
		"s" or "sec" => TimeSpan.FromSeconds( 1 ),
		"m" or "min" => TimeSpan.FromMinutes( 1 ),
		"h" => TimeSpan.FromHours( 1 ),
		"d" or "j" => TimeSpan.FromDays( 1 ),
		"w" or "sem" => TimeSpan.FromDays( 7 ),
		"mo" => TimeSpan.FromDays( 30 ),
		"y" or "a" => TimeSpan.FromDays( 365 ),
		_ => null
	};

	/// <summary>
	/// Compact form such as <c>1d12h</c>, or <c>perm</c> for null. Round-trips through <see cref="TryParse"/>.
	/// </summary>
	public static string Format( TimeSpan? duration )
	{
		if ( duration is null )
			return "perm";

		var value = duration.Value;
		var builder = new StringBuilder();
		Append( builder, (int)value.TotalDays, "d" );
		Append( builder, value.Hours, "h" );
		Append( builder, value.Minutes, "m" );
		if ( builder.Length == 0 )
			Append( builder, Math.Max( 1, value.Seconds ), "s" );
		return builder.ToString();
	}

	static void Append( StringBuilder builder, int amount, string unit )
	{
		if ( amount > 0 )
			builder.Append( amount.ToString( CultureInfo.InvariantCulture ) ).Append( unit );
	}
}
