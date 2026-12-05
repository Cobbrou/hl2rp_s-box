#nullable enable

namespace Nexus.UI;

/// <summary>
/// Client-side list of recent notifications, filled by <see cref="NexusServer.Notify"/> and shown by
/// <see cref="NotificationToasts"/>. Lives on the UI object created by <see cref="NexusUi"/>.
/// </summary>
[Title( "Notification Feed" ), Category( "Nexus" ), Icon( "notifications" )]
public sealed class NotificationFeed : Component
{
	const int MaxShown = 5;

	public static NotificationFeed? Current => Game.ActiveScene?.Get<NotificationFeed>();

	/// <summary>
	/// Seconds a notification stays on screen.
	/// </summary>
	[Property] public float Lifetime { get; set; } = 6f;

	readonly List<Notification> items = new();
	int nextId;

	public IReadOnlyList<Notification> Items => items;

	/// <summary>
	/// Changes whenever the visible list changes, for UI build hashes.
	/// </summary>
	public int Version { get; private set; }

	public void Push( string text, NotificationKind kind )
	{
		items.Add( new Notification { Id = nextId++, Text = text, Kind = kind, Age = 0 } );
		while ( items.Count > MaxShown )
			items.RemoveAt( 0 );
		Version++;
	}

	protected override void OnUpdate()
	{
		if ( items.RemoveAll( n => n.Age > Lifetime ) > 0 )
			Version++;
	}
}
