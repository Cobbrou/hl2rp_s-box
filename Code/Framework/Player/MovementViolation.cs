namespace Nexus.Player;

/// <summary>
/// A suspicious movement sample found by <see cref="MovementMonitor"/>.
/// <see cref="Kind"/> is <c>speed</c>, <c>rise</c> or <c>teleport</c>.
/// </summary>
public sealed record MovementViolation( string Kind, Vector3 From, Vector3 To, float Seconds, float Speed, int Suppressed );
