#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Inventory;
using Nexus.Player;

namespace Nexus.Interaction;

/// <summary>
/// Host-only service powering the contextual E interaction menu and cancelable timed progress bars
/// (docs/07-ui-ux.md §1, "Menu d'interaction" and "Barre de progression").
/// </summary>
public sealed class InteractionService
{
	const float MaxMoveDuringAction = 36f;

	readonly Scene scene;
	readonly PawnService pawns;
	readonly InventorySettings settings;
	readonly Func<IEnumerable<IInteractionHooks>> hooks;
	readonly Func<float> clock;
	readonly Action<Connection, InteractionMenuSnapshot> sendMenu;
	readonly Action<Connection> sendCloseMenu;
	readonly Action<Connection, ProgressBarState> sendProgress;
	readonly Action<Connection, InteractionInspectSnapshot> sendInspect;

	readonly Dictionary<Guid, GameObject> pendingTargets = new();
	readonly Dictionary<Guid, TimedAction> activeActions = new();

	sealed class TimedAction
	{
		public Connection Connection { get; init; } = null!;
		public PlayerContext Context { get; init; } = null!;
		public GameObject Target { get; init; } = null!;
		public IInteractable Interactable { get; init; } = null!;
		public string OptionId { get; init; } = "";
		public Vector3 StartPosition { get; init; }
		public Vector3 TargetStartPosition { get; init; }
		public bool CancelIfTargetMoves { get; init; }
		public float StartedAt { get; init; }
		public float DurationSeconds { get; init; }
		public float MaxRange { get; init; }
	}

	public InteractionService(
		Scene scene,
		PawnService pawns,
		InventorySettings settings,
		Func<IEnumerable<IInteractionHooks>> hooks,
		Func<float> clock,
		Action<Connection, InteractionMenuSnapshot> sendMenu,
		Action<Connection> sendCloseMenu,
		Action<Connection, ProgressBarState> sendProgress,
		Action<Connection, InteractionInspectSnapshot> sendInspect )
	{
		this.scene = scene;
		this.pawns = pawns;
		this.settings = settings;
		this.hooks = hooks;
		this.clock = clock;
		this.sendMenu = sendMenu;
		this.sendCloseMenu = sendCloseMenu;
		this.sendProgress = sendProgress;
		this.sendInspect = sendInspect;
	}

	/// <summary>
	/// Player pressed E: resolve the looked-at interactable on the host, then either run its single action
	/// immediately or send the contextual menu to the caller.
	/// </summary>
	public void HandleInteract( PlayerContext ctx, GameObject? clientHint )
	{
		if ( !ctx.HasCharacter )
			return;

		// Ignore E while a timed action is already running.
		if ( activeActions.ContainsKey( ctx.Connection.Id ) )
			return;

		var pawn = pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() || pawn.IsObserver )
			return;

		if ( pawn.IsIncapacitated )
		{
			ctx.Notify( "err.pawn.incapacitated" );
			return;
		}

		var range = settings.InteractRange;
		var target = ResolveTarget( pawn, clientHint, range );
		if ( target is null )
			return;

		var interactable = target.Components.Get<IInteractable>();
		if ( interactable is null )
			return;

		var options = CollectOptions( ctx, target, interactable );
		if ( options.Count == 0 )
			return;

		pendingTargets[ctx.Connection.Id] = target;

		if ( options.Count == 1 )
		{
			StartOrExecute( ctx, pawn, target, interactable, options[0] );
			return;
		}

		var title = ResolveTitle( ctx, target, interactable );
		sendMenu( ctx.Connection, new InteractionMenuSnapshot
		{
			TargetId = target.Id,
			Title = title,
			Options = options
		} );
	}

	/// <summary>
	/// Player picked one option from the contextual menu.
	/// </summary>
	public void HandleSelectOption( PlayerContext ctx, Guid targetId, string optionId )
	{
		if ( !ctx.HasCharacter || activeActions.ContainsKey( ctx.Connection.Id ) )
			return;

		var pawn = pawns.Get( ctx.Connection );
		if ( pawn is null || !pawn.IsValid() || pawn.IsObserver || pawn.IsIncapacitated )
			return;

		if ( !pendingTargets.TryGetValue( ctx.Connection.Id, out var target ) || !target.IsValid() || target.Id != targetId )
			return;

		var interactable = target.Components.Get<IInteractable>();
		if ( interactable is null )
			return;

		var maxRange = EffectiveRange( interactable );
		if ( !IsInRange( pawn, target, maxRange ) )
		{
			ctx.Notify( "err.interaction.too_far" );
			return;
		}

		var options = CollectOptions( ctx, target, interactable );
		var chosen = options.FirstOrDefault( o => string.Equals( o.Id, optionId, StringComparison.OrdinalIgnoreCase ) );
		if ( chosen is null )
			return;

		sendCloseMenu( ctx.Connection );
		StartOrExecute( ctx, pawn, target, interactable, chosen );
	}

	/// <summary>
	/// Show a full-text inspection card to one player (used by Examine on pawns and items).
	/// </summary>
	public void ShowInspect( Connection connection, string title, string body )
	{
		sendInspect( connection, new InteractionInspectSnapshot { Title = title, Body = body } );
	}

	/// <summary>
	/// Cancel any timed action running for <paramref name="connection"/>.
	/// </summary>
	public void Cancel( Connection connection, string? reasonKey = null )
	{
		pendingTargets.Remove( connection.Id );

		if ( !activeActions.Remove( connection.Id ) )
			return;

		if ( connection.IsActive )
		{
			sendProgress( connection, new ProgressBarState { Active = false } );
			if ( reasonKey is not null )
				NexusServer.Current?.Notify( connection, reasonKey );
		}
	}

	/// <summary>
	/// Clean up state when a player disconnects or unloads their character.
	/// </summary>
	public void Forget( Connection connection )
	{
		Cancel( connection );
	}

	/// <summary>
	/// Advance all active timed actions on the host. Called each frame from <see cref="NexusServer.OnUpdate"/>.
	/// </summary>
	public void Tick()
	{
		if ( activeActions.Count == 0 )
			return;

		var now = clock();
		foreach ( var (connId, action) in activeActions.ToList() )
		{
			if ( !action.Connection.IsActive || !action.Target.IsValid() )
			{
				Cancel( action.Connection );
				continue;
			}

			var pawn = pawns.Get( action.Connection );
			if ( pawn is null || !pawn.IsValid() || pawn.IsObserver || pawn.IsIncapacitated )
			{
				Cancel( action.Connection );
				continue;
			}

			if ( Vector3.DistanceBetween( pawn.WorldPosition, action.StartPosition ) > MaxMoveDuringAction
				|| (action.CancelIfTargetMoves && Vector3.DistanceBetween( action.Target.WorldPosition, action.TargetStartPosition ) > MaxMoveDuringAction)
				|| !IsInRange( pawn, action.Target, action.MaxRange ) )
			{
				Cancel( action.Connection, "err.interaction.cancelled" );
				continue;
			}

			if ( now - action.StartedAt >= action.DurationSeconds )
			{
				activeActions.Remove( connId );
				sendProgress( action.Connection, new ProgressBarState { Active = false } );
				_ = ExecuteAsync( action.Context, action.Target, action.Interactable, action.OptionId );
			}
		}
	}

	void StartOrExecute( PlayerContext ctx, NexusPawn pawn, GameObject target, IInteractable interactable, InteractionOption option )
	{
		if ( option.DurationSeconds > 0f )
		{
			var label = string.IsNullOrEmpty( option.ProgressLabelKey ) ? option.LabelKey : option.ProgressLabelKey;
			activeActions[ctx.Connection.Id] = new TimedAction
			{
				Connection = ctx.Connection,
				Context = ctx,
				Target = target,
				Interactable = interactable,
				OptionId = option.Id,
				StartPosition = pawn.WorldPosition,
				TargetStartPosition = target.WorldPosition,
				CancelIfTargetMoves = target.GetComponent<NexusPawn>() is not null,
				StartedAt = clock(),
				DurationSeconds = option.DurationSeconds,
				MaxRange = EffectiveRange( interactable )
			};

			sendProgress( ctx.Connection, new ProgressBarState
			{
				Active = true,
				LabelKey = label,
				DurationSeconds = option.DurationSeconds
			} );
			return;
		}

		_ = ExecuteAsync( ctx, target, interactable, option.Id );
	}

	async Task ExecuteAsync( PlayerContext ctx, GameObject target, IInteractable interactable, string optionId )
	{
		try
		{
			foreach ( var hook in hooks() )
			{
				var (handled, hookMessage) = await hook.TryExecuteInteraction( ctx, target, optionId );
				if ( handled )
				{
					if ( hookMessage is not null )
						ctx.Notify( hookMessage );
					return;
				}
			}

			var message = await interactable.ExecuteInteraction( ctx, optionId );
			if ( message is not null )
				ctx.Notify( message );
		}
		catch ( Exception e )
		{
			ctx.Server.Logger?.Write( "interaction.error", $"Interaction '{optionId}' failed: {e.Message}", ctx.Actor );
			ctx.Notify( "err.generic" );
		}
	}

	List<InteractionOption> CollectOptions( PlayerContext ctx, GameObject target, IInteractable interactable )
	{
		var list = interactable.GetInteractionOptions( ctx ).ToList();
		foreach ( var hook in hooks() )
			hook.CollectInteractionOptions( ctx, target, list );

		return list.OrderBy( o => o.Order ).ToList();
	}

	GameObject? ResolveTarget( NexusPawn pawn, GameObject? clientHint, float defaultRange )
	{
		if ( clientHint.IsValid() )
		{
			var candidate = InteractionTargetFinder.FindInteractableObject( clientHint );
			if ( candidate is not null && candidate != pawn.GameObject )
			{
				var interactable = candidate.Components.Get<IInteractable>();
				var targetPawn = candidate.GetComponent<NexusPawn>();
				if ( interactable is not null && (targetPawn is null || !targetPawn.IsObserver) )
				{
					var maxRange = EffectiveRange( interactable );
					if ( IsInRange( pawn, candidate, maxRange ) && HasLineOfSight( pawn, candidate ) )
						return candidate;
				}
			}
		}

		return InteractionTargetFinder.Find( scene, pawn, defaultRange );
	}

	string ResolveTitle( PlayerContext ctx, GameObject target, IInteractable interactable )
	{
		// For another player, respect recognition: never leak an unknown character's real name!
		if ( target.GetComponent<NexusPawn>() is { } otherPawn )
		{
			var otherConn = otherPawn.GameObject.Network.Owner;
			var otherChar = otherConn is not null ? ctx.Server.Characters?.GetActive( otherConn ) : null;
			if ( otherChar is not null && ctx.Character is not null && ctx.Server.Recognition is not null )
			{
				return ctx.Server.Recognition.KnownName( ctx.Character, otherChar )
					?? Characters.CharacterValidator.Excerpt( otherChar.Description, 48 );
			}
		}

		return interactable.GetInteractionTitle();
	}

	float EffectiveRange( IInteractable interactable )
	{
		var custom = interactable.GetInteractionRange();
		return custom > 0f ? custom : settings.InteractRange;
	}

	static bool IsInRange( NexusPawn pawn, GameObject target, float maxRange )
	{
		return Vector3.DistanceBetween( pawn.EyePosition, target.WorldPosition ) <= maxRange + 24f;
	}

	bool HasLineOfSight( NexusPawn pawn, GameObject target )
	{
		var targetPoint = target.GetComponent<NexusPawn>() is { } other ? other.EyePosition : target.WorldPosition;
		var trace = scene.Trace.Ray( pawn.EyePosition, targetPoint )
			.IgnoreGameObjectHierarchy( pawn.GameObject )
			.IgnoreGameObjectHierarchy( target )
			.Run();
		return !trace.Hit;
	}
}
