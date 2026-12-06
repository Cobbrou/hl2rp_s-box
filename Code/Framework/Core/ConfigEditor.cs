#nullable enable

using System;
using System.Collections;
using System.Globalization;

namespace Nexus;

/// <summary>
/// Reads and changes <see cref="ServerConfig"/> values by dotted path (<c>death.respawnSeconds</c>,
/// <c>chat.cooldowns.ooc</c>) for <c>/config</c> (docs/08-administration.md §3). Changes the live object, so
/// services holding a section see the new value at once. Host only.
/// Owners, roles and the schema version can only be edited in <c>config.json</c>: they decide who is staff.
/// </summary>
public sealed class ConfigEditor
{
	static readonly string[] Protected = { "owners", "roles", "schemaVersion" };

	readonly ServerConfig config;

	public ConfigEditor( ServerConfig config )
	{
		this.config = config;
	}

	/// <summary>
	/// Outcome of a read or write. <see cref="Error"/> is a localization token, or null on success.
	/// </summary>
	public sealed record Result( string? Error, string Path = "", string Value = "", string Previous = "" );

	/// <summary>
	/// The value at <paramref name="path"/>, or every value of a section as <c>key=value</c> pairs.
	/// </summary>
	public Result Get( string path )
	{
		var resolved = Walk( path, forWrite: false );
		if ( resolved.Error is not null )
			return new Result( resolved.Error, path );

		var (owner, property, key) = (resolved.Owner!, resolved.Property, resolved.Key);
		if ( property is null )
			return new Result( null, resolved.Path, DescribeSection( owner ) );

		var value = property.GetValue( owner );
		if ( key is not null )
			return new Result( null, resolved.Path, value is IDictionary map && map.Contains( key ) ? Format( map[key] ) : "-" );

		return new Result( null, resolved.Path, IsLeaf( property.PropertyType ) || value is IList or IDictionary ? Format( value ) : DescribeSection( value ) );
	}

	/// <summary>
	/// Set a scalar, a numeric dictionary entry (<c>-</c> removes it) or a string list (comma-separated, <c>-</c> empties it).
	/// Does not save: the caller persists the config once the change is accepted.
	/// </summary>
	public Result Set( string path, string text )
	{
		var resolved = Walk( path, forWrite: true );
		if ( resolved.Error is not null )
			return new Result( resolved.Error, path );

		var (owner, property, key) = (resolved.Owner!, resolved.Property, resolved.Key);
		if ( property is null || !property.CanWrite )
			return new Result( "err.config.not_editable", resolved.Path );

		var type = property.PropertyType;
		var current = property.GetValue( owner );
		text = text.Trim();

		if ( key is not null )
		{
			if ( current is not IDictionary map )
				return new Result( "err.config.unknown_key", resolved.Path );

			var valueType = TypeLibrary.GetGenericArguments( type )[1];
			var previous = map.Contains( key ) ? Format( map[key] ) : "-";
			if ( text == "-" )
			{
				map.Remove( key );
				return new Result( null, resolved.Path, "-", previous );
			}

			if ( !TryConvert( text, valueType, out var entry ) )
				return new Result( "err.config.bad_value", resolved.Path, text );

			map[key] = entry;
			return new Result( null, resolved.Path, Format( entry ), previous );
		}

		if ( current is IList list && type.IsGenericType && TypeLibrary.GetGenericArguments( type )[0] == typeof( string ) )
		{
			var previous = Format( list );
			list.Clear();
			if ( text != "-" )
			{
				foreach ( var item in text.Split( ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) )
					list.Add( item );
			}
			return new Result( null, resolved.Path, Format( list ), previous );
		}

		if ( !IsLeaf( type ) )
			return new Result( "err.config.not_editable", resolved.Path );

		if ( !TryConvert( text, type, out var converted ) )
			return new Result( "err.config.bad_value", resolved.Path, text );

		var before = Format( current );
		property.SetValue( owner, converted );
		return new Result( null, resolved.Path, Format( converted ), before );
	}

	sealed record Resolved( string? Error, object? Owner = null, PropertyDescription? Property = null, string? Key = null, string Path = "" );

	/// <summary>
	/// Follow the path through config sections. Ends on a property, a dictionary key, or (reads only) a section.
	/// </summary>
	Resolved Walk( string path, bool forWrite )
	{
		var parts = path.Split( '.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
		if ( parts.Length == 0 )
			return forWrite ? new Resolved( "err.config.unknown_key" ) : new Resolved( null, config, Path: "" );

		if ( Protected.Any( p => string.Equals( p, parts[0], StringComparison.OrdinalIgnoreCase ) ) )
			return new Resolved( "err.config.protected" );

		object owner = config;
		var shown = new List<string>();
		for ( var i = 0; i < parts.Length; i++ )
		{
			var property = FindProperty( owner, parts[i] );
			if ( property is null )
				return new Resolved( "err.config.unknown_key" );

			shown.Add( CamelCase( property.Name ) );
			var value = property.GetValue( owner );
			var last = i == parts.Length - 1;

			if ( value is IDictionary && i == parts.Length - 2 )
				return new Resolved( null, owner, property, parts[^1], string.Join( ".", shown ) + "." + parts[^1] );

			if ( last )
				return new Resolved( null, owner, property, Path: string.Join( ".", shown ) );

			if ( value is null || IsLeaf( property.PropertyType ) || value is IList or IDictionary )
				return new Resolved( "err.config.unknown_key" );

			owner = value;
		}

		return new Resolved( "err.config.unknown_key" );
	}

	static PropertyDescription? FindProperty( object owner, string name )
	{
		var type = TypeLibrary.GetType( owner.GetType() );
		return type?.Properties.FirstOrDefault( p => !p.IsStatic && p.CanRead && string.Equals( p.Name, name, StringComparison.OrdinalIgnoreCase ) );
	}

	static string DescribeSection( object? section )
	{
		if ( section is null )
			return "-";

		var type = TypeLibrary.GetType( section.GetType() );
		if ( type is null )
			return Format( section );

		var pairs = type.Properties
			.Where( p => !p.IsStatic && p.CanRead && !Protected.Any( x => string.Equals( x, p.Name, StringComparison.OrdinalIgnoreCase ) ) )
			.Select( p =>
			{
				var value = p.GetValue( section );
				return CamelCase( p.Name ) + "=" + (IsLeaf( p.PropertyType ) || value is IList or IDictionary ? Format( value ) : "{…}");
			} );
		return string.Join( ", ", pairs );
	}

	static bool IsLeaf( Type type ) => type == typeof( string ) || type == typeof( bool ) || type == typeof( int ) || type == typeof( long )
		|| type == typeof( float ) || type == typeof( double ) || type.IsEnum;

	/// <summary>
	/// Parse an invariant-culture value. Numbers must be finite and not negative: no setting means anything below zero.
	/// </summary>
	static bool TryConvert( string text, Type type, out object? value )
	{
		value = null;
		var styles = NumberStyles.Float;
		var culture = CultureInfo.InvariantCulture;

		if ( type == typeof( string ) )
		{
			value = text == "-" ? "" : text;
			return true;
		}

		if ( type == typeof( bool ) )
		{
			var lower = text.ToLowerInvariant();
			if ( lower is "true" or "1" or "on" or "yes" or "oui" ) value = true;
			else if ( lower is "false" or "0" or "off" or "no" or "non" ) value = false;
			return value is not null;
		}

		if ( type == typeof( int ) && int.TryParse( text, NumberStyles.Integer, culture, out var i ) && i >= 0 ) value = i;
		else if ( type == typeof( long ) && long.TryParse( text, NumberStyles.Integer, culture, out var l ) && l >= 0 ) value = l;
		else if ( type == typeof( float ) && float.TryParse( text, styles, culture, out var f ) && float.IsFinite( f ) && f >= 0 ) value = f;
		else if ( type == typeof( double ) && double.TryParse( text, styles, culture, out var d ) && double.IsFinite( d ) && d >= 0 ) value = d;
		else if ( type.IsEnum && Enum.TryParse( type, text, ignoreCase: true, out var e ) && Enum.IsDefined( type, e! ) ) value = e;

		return value is not null;
	}

	static string Format( object? value ) => value switch
	{
		null => "-",
		string s => s.Length == 0 ? "\"\"" : s,
		bool b => b ? "true" : "false",
		IFormattable f => f.ToString( null, CultureInfo.InvariantCulture ),
		IDictionary map => "{" + string.Join( ", ", map.Keys.Cast<object>().Select( k => $"{k}={Format( map[k] )}" ) ) + "}",
		IEnumerable list => "[" + string.Join( ", ", list.Cast<object>().Select( Format ) ) + "]",
		_ => value.ToString() ?? "-"
	};

	static string CamelCase( string name ) => name.Length == 0 ? name : char.ToLowerInvariant( name[0] ) + name[1..];
}
