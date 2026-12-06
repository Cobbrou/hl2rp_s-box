#nullable enable

namespace Nexus.Economy;

/// <summary>
/// Extension point allowing the schema to restrict vendor access (e.g. by civil status or licence)
/// without introducing schema dependencies in <c>Code/Framework/</c> (ADR 0003).
/// </summary>
public interface IVendorHooks
{
	/// <summary>
	/// Return an error localization key to deny access to <paramref name="vendor"/>, or null to allow.
	/// </summary>
	string? CanAccessVendor( PlayerContext ctx, VendorDefinition vendor ) => null;
}
