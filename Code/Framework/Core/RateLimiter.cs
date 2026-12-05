#nullable enable

using System;

namespace Nexus;

/// <summary>
/// Token bucket per (connection, action). Every [Rpc.Host] entry point and command goes through it. Host only.
/// </summary>
public sealed class RateLimiter
{
	readonly Func<double> clock;
	readonly Dictionary<(Guid Connection, string Action), Bucket> buckets = new();

	/// <param name="clock">Current time in seconds, monotonic (e.g. <c>RealTime.Now</c>).</param>
	public RateLimiter( Func<double> clock )
	{
		this.clock = clock;
	}

	/// <summary>
	/// Allow on average <paramref name="max"/> actions every <paramref name="perSeconds"/>, with bursts of up to <paramref name="max"/>.
	/// Returns false (and consumes nothing) when the caller is over the limit.
	/// </summary>
	public bool TryConsume( Guid connectionId, string action, int max, float perSeconds )
	{
		if ( max <= 0 )
			return false;

		var now = clock();
		var key = (connectionId, action);

		if ( !buckets.TryGetValue( key, out var bucket ) )
		{
			bucket = new Bucket { Tokens = max, LastRefill = now };
			buckets[key] = bucket;
		}

		var refillPerSecond = max / Math.Max( perSeconds, 0.001 );
		bucket.Tokens = Math.Min( max, bucket.Tokens + (now - bucket.LastRefill) * refillPerSecond );
		bucket.LastRefill = now;

		if ( bucket.Tokens < 1 )
			return false;

		bucket.Tokens -= 1;
		return true;
	}

	/// <summary>
	/// Drop every bucket of a connection, e.g. when it disconnects.
	/// </summary>
	public void Forget( Guid connectionId )
	{
		foreach ( var key in buckets.Keys.Where( k => k.Connection == connectionId ).ToList() )
		{
			buckets.Remove( key );
		}
	}

	sealed class Bucket
	{
		public double Tokens;
		public double LastRefill;
	}
}
