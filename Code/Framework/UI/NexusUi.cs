#nullable enable

namespace Nexus.UI;

/// <summary>
/// Builds the local screen UI (menu, toasts…) so a map only needs a NexusServer object, not a UI setup.
/// The object is local to each machine (<see cref="NetworkMode.Never"/>) and skipped on dedicated servers.
/// </summary>
public static class NexusUi
{
	public const string ObjectName = "Nexus UI";

	public static void EnsureCreated( Scene scene )
	{
		if ( Application.IsDedicatedServer || scene.Get<NotificationFeed>() is not null )
			return;

		var go = scene.CreateObject();
		go.Name = ObjectName;
		go.NetworkMode = NetworkMode.Never;

		go.AddComponent<ScreenPanel>();
		go.AddComponent<UiPreferences>();
		go.AddComponent<MenuCameraController>();
		go.AddComponent<NotificationFeed>();
		go.AddComponent<CharacterMenu>();
		go.AddComponent<CitizenHud>();
		go.AddComponent<InventoryPanel>();
		go.AddComponent<VendorPanel>();
		go.AddComponent<LookAtLabel>();
		go.AddComponent<InteractionMenu>();
		go.AddComponent<ActionProgressBar>();
		go.AddComponent<WeaponStatusHud>();
		go.AddComponent<DeathScreen>();
		go.AddComponent<Scoreboard>();
		go.AddComponent<AdminPanel>();
		go.AddComponent<Chatbox>();
		go.AddComponent<NotificationToasts>();
	}
}
