#nullable enable

using System;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Commands;

namespace Nexus.HL2.Combine;

/// <summary>
/// Scene system wiring the Urban Alert Level into persistence, chat commands (<c>/alert</c>) and clients.
/// </summary>
public sealed class AlertSystem : GameObjectSystem<AlertSystem>, ICommandHooks, ICharacterHooks
{
	public AlertService Service { get; } = new();

	bool initialized;
	bool clientComponentAdded;

	public AlertSystem( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 0, OnUpdate, "AlertSystem" );
	}

	void OnUpdate()
	{
		var server = Scene.Get<NexusServer>();
		if ( server is null )
			return;

		if ( !clientComponentAdded )
		{
			server.GameObject.GetOrAddComponent<AlertClient>();
			clientComponentAdded = true;
		}

		if ( !Networking.IsHost || !server.IsReady || initialized )
			return;

		initialized = true;
		Service.LoadFromWorldState( server );
		AlertNet.Broadcast( Service.CurrentLevel, playSound: false );
	}

	void ICharacterHooks.OnCharacterLoaded( AccountSession account, CharacterRecord character )
	{
		AlertNet.SendTo( account.Connection, Service.CurrentLevel );
	}

	void ICommandHooks.RegisterCommands( CommandRegistry registry )
	{
		registry.Register( new CommandDefinition
		{
			Name = "alert",
			Arguments = new[] { new CommandArgument( "level", CommandArgumentType.Word, IsOptional: true ) },
			HelpKey = "cmd.alert.help",
			Handler = ctx =>
			{
				if ( !ctx.Has( "level" ) )
				{
					return CommandResult.Success( "hl2.alert.current", new Dictionary<string, string>
					{
						["Level"] = "#" + AlertLevelInfo.LabelKey( Service.CurrentLevel )
					} );
				}

				if ( !AlertService.CanChange( ctx.Caller ) )
					return CommandResult.Fail( "err.command.no_permission" );

				var raw = ctx.GetText( "level" );
				if ( !AlertLevelInfo.TryParse( raw, out var level ) )
				{
					return CommandResult.Fail( "err.hl2.alert_unknown", new Dictionary<string, string>
					{
						["Value"] = raw,
						["Values"] = AlertLevelInfo.ValidValuesList()
					} );
				}

				_ = ApplyCommand( ctx.Caller, level );
				return CommandResult.Success();
			}
		} );
	}

	async System.Threading.Tasks.Task ApplyCommand( PlayerContext caller, AlertLevel level )
	{
		var error = await Service.TrySetLevel( caller, level );
		if ( error is not null )
			caller.Notify( error );
	}
}
