namespace Nexus;

/// <summary>
/// The single permission check used by gameplay code: <c>Permissions.Has( ctx, "hl2.cp.datafile.edit" )</c>.
/// Never compare roles or ranks by name.
/// </summary>
public static class Permissions
{
	public static bool Has( PlayerContext ctx, string node ) => ctx.Has( node );
}
