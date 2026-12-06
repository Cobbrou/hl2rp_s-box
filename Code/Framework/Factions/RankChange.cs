#nullable enable

namespace Nexus.Factions;

/// <summary>
/// Outcome of <see cref="RankPromotion.Evaluate"/>: the rank to apply, or a localization error key.
/// </summary>
public sealed class RankChange
{
	public RankDefinition? NewRank { get; private init; }
	public string? ErrorKey { get; private init; }
	public bool Ok => NewRank is not null;

	public static RankChange To( RankDefinition rank ) => new() { NewRank = rank };
	public static RankChange Fail( string errorKey ) => new() { ErrorKey = errorKey };
}
