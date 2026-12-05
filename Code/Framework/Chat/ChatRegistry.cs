#nullable enable

using System;

namespace Nexus.Chat;

/// <summary>
/// Every chat class of the gamemode, framework and schema alike, found by command word or prefix. Host only.
/// </summary>
public sealed class ChatRegistry
{
	readonly List<ChatClass> classes = new();
	readonly Dictionary<string, ChatClass> byId = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<string, ChatClass> byCommand = new( StringComparer.OrdinalIgnoreCase );

	public IReadOnlyList<ChatClass> All => classes;

	/// <summary>
	/// The class of lines typed without a command or prefix, or null if none is registered.
	/// </summary>
	public ChatClass? Default { get; private set; }

	public void Register( ChatClass chatClass )
	{
		// Framework classes use a bare id ("ic"), schema classes a namespaced one ("hl2.radio").
		if ( !ContentId.IsValidLocal( chatClass.Id ) && !ContentId.IsValid( chatClass.Id ) )
			throw new InvalidOperationException( $"Chat class id '{chatClass.Id}' must be lowercase letters, digits and underscores" );

		if ( byId.ContainsKey( chatClass.Id ) )
			throw new InvalidOperationException( $"Chat class '{chatClass.Id}' is already registered" );

		var taken = chatClass.Commands.FirstOrDefault( byCommand.ContainsKey );
		if ( taken is not null )
			throw new InvalidOperationException( $"Chat command '/{taken}' is already registered" );

		var prefix = chatClass.Prefixes.FirstOrDefault( p => classes.Any( c => c.Prefixes.Contains( p ) ) );
		if ( prefix is not null )
			throw new InvalidOperationException( $"Chat prefix '{prefix}' is already registered" );

		if ( chatClass.IsDefault && Default is not null )
			throw new InvalidOperationException( $"'{Default.Id}' is already the default chat class" );

		if ( chatClass.Scope == ChatScope.Permission && string.IsNullOrEmpty( chatClass.ListenPermission ) )
			throw new InvalidOperationException( $"Chat class '{chatClass.Id}' needs a ListenPermission" );

		classes.Add( chatClass );
		byId[chatClass.Id] = chatClass;
		foreach ( var command in chatClass.Commands )
		{
			byCommand[command] = chatClass;
		}

		if ( chatClass.IsDefault )
			Default = chatClass;
	}

	public ChatClass? Get( string id ) => byId.TryGetValue( id, out var chatClass ) ? chatClass : null;

	public ChatClass? FindCommand( string word ) => byCommand.TryGetValue( word, out var chatClass ) ? chatClass : null;

	/// <summary>
	/// The class whose prefix starts <paramref name="line"/>, longest prefix first, and the prefix itself.
	/// </summary>
	public (ChatClass Class, string Prefix)? FindPrefix( string line )
	{
		(ChatClass, string)? best = null;
		foreach ( var chatClass in classes )
		{
			foreach ( var prefix in chatClass.Prefixes )
			{
				if ( line.StartsWith( prefix, StringComparison.Ordinal ) && (best is null || prefix.Length > best.Value.Item2.Length) )
					best = (chatClass, prefix);
			}
		}

		return best;
	}
}
