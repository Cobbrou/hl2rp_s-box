#nullable enable

using Nexus.Player;

namespace Nexus.Commands;

/// <summary>
/// Staff commands that ship with the framework (docs/08-administration.md §3). Registered by <see cref="NexusServer"/>.
/// </summary>
public static class AdminCommands
{
	const float TeleportDistance = 64f;

	public static void Register( CommandRegistry registry, PawnService pawns )
	{
		var player = new CommandArgument( "player", CommandArgumentType.Player );

		registry.Register( new CommandDefinition
		{
			Name = "goto",
			Permission = "nexus.admin.teleport",
			Arguments = new[] { player },
			HelpKey = "cmd.goto.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				if ( target.Connection == ctx.Caller.Connection )
					return CommandResult.Fail( "err.command.self" );

				var mine = pawns.Get( ctx.Caller.Connection );
				if ( mine is null )
					return CommandResult.Fail( "err.command.no_pawn" );

				var theirs = pawns.Get( target.Connection );
				if ( theirs is null )
					return CommandResult.Fail( "err.command.target_no_pawn", new() { ["Name"] = target.Connection.Name } );

				// Land in front of the target, facing them.
				var forward = Facing( theirs ).Forward;
				pawns.Teleport( mine, theirs.WorldPosition + forward * TeleportDistance, Rotation.LookAt( -forward ).Angles() );
				return CommandResult.Success( "cmd.goto.done", new() { ["Name"] = target.Connection.Name } );
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "bring",
			Permission = "nexus.admin.teleport",
			Arguments = new[] { player },
			HelpKey = "cmd.bring.help",
			Handler = ctx =>
			{
				var target = ctx.GetPlayer( "player" );
				if ( target.Connection == ctx.Caller.Connection )
					return CommandResult.Fail( "err.command.self" );

				var mine = pawns.Get( ctx.Caller.Connection );
				if ( mine is null )
					return CommandResult.Fail( "err.command.no_pawn" );

				var theirs = pawns.Get( target.Connection );
				if ( theirs is null )
					return CommandResult.Fail( "err.command.target_no_pawn", new() { ["Name"] = target.Connection.Name } );

				// Put the target in front of the caller, facing them.
				var forward = Facing( mine ).Forward;
				pawns.Teleport( theirs, mine.WorldPosition + forward * TeleportDistance, Rotation.LookAt( -forward ).Angles() );
				return CommandResult.Success( "cmd.bring.done", new() { ["Name"] = target.Connection.Name } );
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "observer",
			Aliases = new[] { "obs" },
			Permission = "nexus.admin.observer",
			HelpKey = "cmd.observer.help",
			Handler = ctx =>
			{
				var mine = pawns.Get( ctx.Caller.Connection );
				if ( mine is null )
					return CommandResult.Fail( "err.command.no_pawn" );

				var enable = !mine.IsObserver;
				pawns.SetObserver( mine, enable );
				return CommandResult.Success( enable ? "cmd.observer.on" : "cmd.observer.off" );
			}
		} );
	}

	/// <summary>
	/// Horizontal look direction of a pawn, as last replicated to the host.
	/// </summary>
	static Rotation Facing( NexusPawn pawn )
	{
		var controller = pawn.GetComponent<PlayerController>();
		var yaw = controller is not null ? controller.EyeAngles.yaw : pawn.WorldRotation.Yaw();
		return Rotation.FromYaw( yaw );
	}
}
