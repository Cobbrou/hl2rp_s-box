#nullable enable

namespace Nexus;

/// <summary>
/// An account role (docs/08-administration.md §1) and the permission nodes it grants.
/// A role gets every node of the role it inherits from.
/// </summary>
public sealed class RoleDefinition
{
	public const string User = "user";
	public const string Moderator = "moderator";
	public const string Admin = "admin";
	public const string SuperAdmin = "superadmin";
	public const string Owner = "owner";

	public string Name { get; set; } = "";
	public string? Inherits { get; set; }

	/// <summary>
	/// Nodes such as <c>nexus.admin.teleport</c>. <c>prefix.*</c> grants everything under the prefix, <c>*</c> grants everything.
	/// </summary>
	public List<string> Permissions { get; set; } = new();

	/// <summary>
	/// The roles written to a fresh config.json. A new list every call: callers may modify it.
	/// </summary>
	public static List<RoleDefinition> CreateDefaults() => new()
	{
		new RoleDefinition { Name = User },
		new RoleDefinition
		{
			Name = Moderator,
			Inherits = User,
			Permissions = { "nexus.admin.panel", "nexus.admin.teleport", "nexus.admin.observer", "nexus.admin.kick", "nexus.admin.logs", "nexus.chat.staff", "nexus.chat.bypass" }
		},
		new RoleDefinition
		{
			Name = Admin,
			Inherits = Moderator,
			Permissions = { "nexus.admin.ban", "nexus.admin.whitelist", "nexus.admin.character.*", "nexus.admin.item.*", "nexus.admin.money.*", "nexus.admin.doors", "nexus.doors.assign", "nexus.admin.event" }
		},
		new RoleDefinition
		{
			Name = SuperAdmin,
			Inherits = Admin,
			Permissions = { "nexus.admin.*", "nexus.config.*" }
		},
		new RoleDefinition
		{
			Name = Owner,
			Inherits = SuperAdmin,
			Permissions = { "*" }
		}
	};
}
