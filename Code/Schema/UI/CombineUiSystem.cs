#nullable enable

namespace Nexus.HL2.UI;

/// <summary>
/// Automatically creates the local HL2 schema screen UI object (<see cref="NetworkMode.Never"/>)
/// on every client, keeping <c>Code/Framework/UI/NexusUi.cs</c> completely schema-free (ADR 0003).
/// </summary>
public sealed class CombineUiSystem : GameObjectSystem<CombineUiSystem>
{
	public const string ObjectName = "Nexus HL2 UI";

	bool created;

	public CombineUiSystem( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 0, EnsureCreated, "CombineUiSystem" );
	}

	void EnsureCreated()
	{
		if ( created || Application.IsDedicatedServer )
			return;

		// Wait until NexusServer has initialized the scene.
		if ( Scene.Get<NexusServer>() is null )
			return;

		created = true;
		if ( Scene.Get<IncapacitatedOverlay>() is not null )
			return;

		var go = Scene.CreateObject();
		go.Name = ObjectName;
		go.NetworkMode = NetworkMode.Never;

		go.AddComponent<ScreenPanel>();
		go.AddComponent<CombineVisorHud>();
		go.AddComponent<CityAlertBanner>();
		go.AddComponent<IncapacitatedOverlay>();
		go.AddComponent<CombineTerminalPanel>();
	}
}
