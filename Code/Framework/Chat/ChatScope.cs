namespace Nexus.Chat;

/// <summary>
/// Who receives a message of a <see cref="ChatClass"/>. Always computed on the host.
/// </summary>
public enum ChatScope
{
	/// <summary>
	/// Players whose pawn is within <see cref="ChatClass.Range"/> of the speaker's pawn.
	/// </summary>
	Local,

	/// <summary>
	/// Every connected player, in the character menu or not.
	/// </summary>
	Global,

	/// <summary>
	/// The speaker and one target player, named by the first word of the message.
	/// </summary>
	Private,

	/// <summary>
	/// The speaker and every player holding <see cref="ChatClass.ListenPermission"/>.
	/// </summary>
	Permission,

	/// <summary>
	/// Recipients computed on the host by <see cref="ChatClass.ResolveRecipients"/> (e.g. radio frequencies).
	/// </summary>
	Custom
}
