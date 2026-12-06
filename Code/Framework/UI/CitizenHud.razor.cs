#nullable enable

using System;
using Nexus.Characters;
using Nexus.Economy;
using Nexus.Player;

namespace Nexus.UI;

/// <summary>
/// Minimalist contextual citizen HUD (docs/07-ui-ux.md §1):
/// subtle reactive center dot, injury-only health indicator with text severity label (never color-only),
/// temporary wallet flash on balance changes (or while holding Alt/Walk), and proximity voice speaker pills
/// respecting character recognition.
/// </summary>
[Title( "Citizen HUD" ), Category( "Nexus" ), Icon( "person" )]
public sealed partial class CitizenHud
{
	public sealed class SpeakerEntry
	{
		public string DisplayName { get; set; } = "";
		public bool IsFiltered { get; set; }
	}

	const float WalletRevealSeconds = 4.5f;
	const float RefreshInterval = 0.1f;

	bool Visible => CharacterClient.Current is { InMenu: false };
	bool HighContrast => UiPreferences.Current?.HighContrast ?? false;
	bool ModalsClosed => !Chatbox.IsAnyOpen && !InventoryPanel.IsAnyOpen && !VendorPanel.IsAnyOpen && !InteractionMenu.IsAnyOpen;
	bool ShowCrosshair => (UiPreferences.Current?.ShowCrosshair ?? true) && ModalsClosed && !IsObserver && !IsUnconscious;

	float Health => CharacterClient.Current?.Health ?? 100f;
	bool ShowHealth => Health < 99.5f && !IsObserver && !IsUnconscious;

	string HealthSeverityClass => Health switch
	{
		< 25f => "critical",
		< 55f => "wounded",
		_ => "bruised"
	};

	string HealthStatusKey => Health switch
	{
		< 25f => "ui.hud.health_critical",
		< 55f => "ui.hud.health_wounded",
		_ => "ui.hud.health_bruised"
	};

	/// <summary>
	/// Local stamina in percent; the bar only shows while it is not full.
	/// </summary>
	int StaminaPercent { get; set; } = 100;
	bool IsWinded { get; set; }
	bool ShowStamina => StaminaPercent < 99 && !IsObserver && !IsUnconscious;
	PawnMovement? localMovement;

	// Alt also slows the walk (PawnMovement): only reveal the balance while standing still.
	bool ShowWallet => !IsObserver && (sinceWalletChange < WalletRevealSeconds || (ModalsClosed && Input.Down( PawnMovement.WalkAction ) && !IsMoving));
	bool IsMoving { get; set; }
	string WalletLabel
	{
		get
		{
			var balance = WalletClient.Current?.Balance ?? 0;
			var data = new Dictionary<string, object> { ["Amount"] = balance.ToString() };
			var phrase = Language.GetPhrase( "ui.economy.balance", data );
			return string.IsNullOrEmpty( phrase ) ? $"{balance}" : phrase;
		}
	}

	bool WeaponRaised { get; set; }
	bool LookingAtInteractable { get; set; }
	bool IsObserver { get; set; }
	bool IsUnconscious { get; set; }
	bool IsLocalSpeaking { get; set; }
	bool HasVoiceFilter { get; set; }
	List<SpeakerEntry> ActiveSpeakers { get; } = new();

	int lastWalletVersion = -1;
	RealTimeSince sinceWalletChange = 999f;
	TimeSince sinceRefresh;
	int pollTick;

	protected override void OnUpdate()
	{
		var walletVersion = WalletClient.Current?.Version ?? -1;
		if ( walletVersion != lastWalletVersion )
		{
			if ( lastWalletVersion >= 0 )
				sinceWalletChange = 0;
			lastWalletVersion = walletVersion;
		}

		UpdateMovementState();

		if ( !Visible || sinceRefresh < RefreshInterval )
			return;

		sinceRefresh = 0;
		RefreshState();
	}

	/// <summary>
	/// Every frame: stamina drains fast enough that the slower <see cref="RefreshState"/> poll would look jerky.
	/// </summary>
	void UpdateMovementState()
	{
		if ( localMovement is null || !localMovement.IsValid() )
		{
			StaminaPercent = 100;
			IsWinded = false;
			IsMoving = false;
			return;
		}

		StaminaPercent = Math.Clamp( (int)MathF.Round( localMovement.StaminaFraction * 100f ), 0, 100 );
		IsWinded = localMovement.IsWinded;
		IsMoving = localMovement.GetComponent<PlayerController>() is { } controller && controller.WishVelocity.WithZ( 0f ).Length > 10f;
	}

	void RefreshState()
	{
		var local = Connection.Local;
		var pawns = Scene.GetAll<NexusPawn>().ToList();
		var mine = local is null ? null : pawns.FirstOrDefault( p => p.Network.OwnerId == local.Id );

		IsObserver = mine?.IsObserver ?? false;
		// Dead counts as unconscious for the HUD: no reticle, no voice pill (the death screen takes over).
		IsUnconscious = mine is not null && (mine.IsUnconscious || mine.IsDead);
		WeaponRaised = mine is not null && !string.IsNullOrEmpty( mine.EquippedWeaponId ) && mine.IsWeaponRaised;
		LookingAtInteractable = LookAtLabel.Current?.IsLookingAtInteractable ?? false;

		localMovement = mine?.GetComponent<PawnMovement>();

		var myVoice = mine?.GetComponent<ProximityVoice>();
		IsLocalSpeaking = myVoice is not null && myVoice.IsRecording && !IsUnconscious && !IsObserver;
		HasVoiceFilter = mine is not null && !string.IsNullOrEmpty( mine.VoiceFilter );

		ActiveSpeakers.Clear();
		foreach ( var pawn in pawns )
		{
			if ( pawn == mine || !pawn.IsValid() || pawn.IsObserver || pawn.IsUnconscious || pawn.IsDead )
				continue;

			var voice = pawn.GetComponent<ProximityVoice>();
			if ( voice is null || !voice.IsListening || voice.Amplitude < 0.02f )
				continue;

			var known = RecognitionClient.Current?.NameOf( pawn.Network.OwnerId );
			var display = known ?? Translate( "ui.hud.voice_unknown" );
			ActiveSpeakers.Add( new SpeakerEntry
			{
				DisplayName = display,
				IsFiltered = !string.IsNullOrEmpty( pawn.VoiceFilter )
			} );
		}

		pollTick++;
	}

	static string Translate( string key )
	{
		var phrase = Language.GetPhrase( key );
		return string.IsNullOrEmpty( phrase ) ? key : phrase;
	}

	protected override int BuildHash()
	{
		return HashCode.Combine(
			Visible,
			HighContrast,
			ShowCrosshair,
			ShowWallet,
			HashCode.Combine( StaminaPercent, IsWinded ),
			CharacterClient.Current?.HealthVersion ?? 0,
			WalletClient.Current?.Version ?? 0,
			pollTick );
	}
}
