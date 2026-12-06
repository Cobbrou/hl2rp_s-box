#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Chat;
using Nexus.Commands;
using Nexus.Interaction;
using Nexus.Items;
using Nexus.Player;

namespace Nexus.HL2.Combine;

/// <summary>
/// Scene system wiring handcuffs, searching/confiscation, escorting and non-lethal knockouts into the framework
/// via <see cref="IInteractionHooks"/>, <see cref="ICombatHooks"/>, <see cref="IChatHooks"/>,
/// <see cref="ICharacterHooks"/> and <see cref="ICommandHooks"/> (ADR 0003).
/// </summary>
public sealed class RestraintSystem : GameObjectSystem<RestraintSystem>,
	IInteractionHooks, ICombatHooks, IChatHooks, ICharacterHooks, ICommandHooks
{
	public const string CuffOptionId = "hl2.cuff";
	public const string UncuffOptionId = "hl2.uncuff";
	public const string SearchOptionId = "hl2.search";
	public const string EscortOptionId = "hl2.escort";
	public const string WakeUpOptionId = "hl2.wakeup";

	public RestraintService Service { get; } = new();

	bool validatorBound;

	public RestraintSystem( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 0, OnUpdate, "RestraintSystem" );
	}

	void OnUpdate()
	{
		if ( !Networking.IsHost )
			return;

		var server = Scene.Get<NexusServer>();
		if ( server is null || !server.IsReady )
			return;

		if ( !validatorBound && server.Inventory is not null )
		{
			server.Inventory.ValidateCharacterSearchAccess = ( ctx, invId ) => Service.ValidateSearchAccess( ctx, invId, RealTime.Now );
			validatorBound = true;
		}

		Service.Tick( server, RealTime.Now );
	}

	void IInteractionHooks.CollectInteractionOptions( PlayerContext ctx, GameObject target, List<InteractionOption> options )
	{
		if ( !ctx.HasCharacter )
			return;

		var targetPawn = target.GetComponent<NexusPawn>();
		if ( targetPawn is null || targetPawn.IsObserver )
			return;

		var myPawn = ctx.Server.Pawns?.Get( ctx.Connection );
		if ( myPawn is null || myPawn == targetPawn || myPawn.IsIncapacitated || myPawn.IsObserver )
			return;

		// A body can only be searched (no consent needed), until the player respawns.
		if ( targetPawn.IsDead )
		{
			options.Add( new InteractionOption
			{
				Id = SearchOptionId,
				LabelKey = "hl2.interact.search_body",
				ProgressLabelKey = "hl2.interact.searching",
				DurationSeconds = 2.0f,
				Order = 40
			} );
			return;
		}

		if ( !targetPawn.IsRestrained )
		{
			if ( Service.HasRestraintTool( ctx ) )
			{
				options.Add( new InteractionOption
				{
					Id = CuffOptionId,
					LabelKey = "hl2.interact.cuff",
					ProgressLabelKey = "hl2.interact.cuffing",
					DurationSeconds = 2.5f,
					Order = 30
				} );
			}
		}
		else
		{
			options.Add( new InteractionOption
			{
				Id = UncuffOptionId,
				LabelKey = "hl2.interact.uncuff",
				ProgressLabelKey = "hl2.interact.uncuffing",
				DurationSeconds = 1.5f,
				Order = 30
			} );

			if ( !targetPawn.IsUnconscious )
			{
				var isMyEscort = targetPawn.EscortedBy == ctx.Connection.Id;
				options.Add( new InteractionOption
				{
					Id = EscortOptionId,
					LabelKey = isMyEscort ? "hl2.interact.escort_stop" : "hl2.interact.escort_start",
					Order = 35
				} );
			}
		}

		// Search is available on restrained/unconscious targets (or voluntarily with consent).
		if ( targetPawn.IsRestrained || targetPawn.IsUnconscious || ctx.Has( "hl2.cp.search" ) )
		{
			options.Add( new InteractionOption
			{
				Id = SearchOptionId,
				LabelKey = "hl2.interact.search",
				ProgressLabelKey = targetPawn.IsRestrained || targetPawn.IsUnconscious ? "hl2.interact.searching" : "",
				DurationSeconds = targetPawn.IsRestrained || targetPawn.IsUnconscious ? 1.5f : 0f,
				Order = 40
			} );
		}

		if ( targetPawn.IsUnconscious )
		{
			options.Add( new InteractionOption
			{
				Id = WakeUpOptionId,
				LabelKey = "hl2.interact.wakeup",
				ProgressLabelKey = "hl2.interact.waking_up",
				DurationSeconds = 2.0f,
				Order = 45
			} );
		}
	}

	async Task<(bool Handled, string? MessageKey)> IInteractionHooks.TryExecuteInteraction( PlayerContext ctx, GameObject target, string optionId )
	{
		var targetPawn = target.GetComponent<NexusPawn>();
		if ( targetPawn is null )
			return (false, null);

		if ( string.Equals( optionId, CuffOptionId, StringComparison.OrdinalIgnoreCase ) )
			return (true, Service.TryRestrain( ctx, targetPawn ));

		if ( string.Equals( optionId, UncuffOptionId, StringComparison.OrdinalIgnoreCase ) )
			return (true, Service.TryUnrestrain( ctx, targetPawn ));

		if ( string.Equals( optionId, EscortOptionId, StringComparison.OrdinalIgnoreCase ) )
			return (true, Service.TryToggleEscort( ctx, targetPawn ));

		if ( string.Equals( optionId, SearchOptionId, StringComparison.OrdinalIgnoreCase ) )
			return (true, await Service.TryOpenSearch( ctx, targetPawn, RealTime.Now ));

		if ( string.Equals( optionId, WakeUpOptionId, StringComparison.OrdinalIgnoreCase ) )
			return (true, Service.TryWakeUp( ctx, targetPawn ));

		return (false, null);
	}

	bool ICombatHooks.OnWeaponAttack( PlayerContext attacker, NexusPawn victimPawn, PlayerContext victim, ItemDefinition weapon, ItemInstance instance )
	{
		return Service.HandleNonLethalStrike( attacker, victimPawn, victim, weapon, RealTime.Now );
	}

	string? IChatHooks.CanSendChat( ChatMessage message )
	{
		// Unconscious characters cannot speak IC (OOC / LOOC / PM / Staff remain allowed).
		if ( !message.Class.UsesRecognition )
			return null;

		var pawn = message.Speaker.Server.Pawns?.Get( message.Speaker.Connection );
		if ( pawn is not null && pawn.IsValid() && pawn.IsUnconscious )
			return "err.hl2.unconscious_no_speech";

		return null;
	}

	void ICombatHooks.OnCharacterDied( PlayerContext? attacker, PlayerContext victim, string cause )
	{
		// Death ends knockouts, searches the victim was running and escorts they led.
		Service.Forget( victim.Server, victim.Connection.Id );
	}

	void ICharacterHooks.OnCharacterUnloaded( AccountSession account, CharacterRecord character )
	{
		var server = Scene.Get<NexusServer>();
		if ( server is not null )
			Service.Forget( server, account.Connection.Id );
	}

	void ICommandHooks.RegisterCommands( CommandRegistry registry )
	{
		registry.Register( new CommandDefinition
		{
			Name = "acceptsearch",
			HelpKey = "cmd.acceptsearch.help",
			Handler = ctx =>
			{
				var key = Service.AcceptSearchConsent( ctx.Caller, RealTime.Now );
				return key is not null && key.StartsWith( "err.", StringComparison.Ordinal )
					? CommandResult.Fail( key )
					: CommandResult.Success( key );
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "uncuff",
			Permission = "nexus.admin.character.edit",
			Arguments = new[] { new CommandArgument( "player", CommandArgumentType.Player ) },
			HelpKey = "cmd.uncuff.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				var pawn = ctx.Caller.Server.Pawns?.Get( target.Connection );
				if ( pawn is null || !pawn.IsValid() )
					return CommandResult.Fail( "err.command.target_no_pawn", new() { ["Name"] = target.Connection.Name } );

				var key = Service.TryUnrestrain( ctx.Caller, pawn, adminOverride: true );
				return key is not null && key.StartsWith( "err.", StringComparison.Ordinal )
					? CommandResult.Fail( key )
					: CommandResult.Success( key );
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "wakeup",
			Permission = "nexus.admin.character.edit",
			Arguments = new[] { new CommandArgument( "player", CommandArgumentType.Player ) },
			HelpKey = "cmd.wakeup.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				var pawn = ctx.Caller.Server.Pawns?.Get( target.Connection );
				if ( pawn is null || !pawn.IsValid() )
					return CommandResult.Fail( "err.command.target_no_pawn", new() { ["Name"] = target.Connection.Name } );

				var key = Service.TryWakeUp( ctx.Caller, pawn, adminOverride: true );
				return key is not null && key.StartsWith( "err.", StringComparison.Ordinal )
					? CommandResult.Fail( key )
					: CommandResult.Success( key );
			}
		} );
	}
}
