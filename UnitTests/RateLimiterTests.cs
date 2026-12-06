namespace Nexus.Tests;

[TestClass]
public class RateLimiterTests
{
	[TestMethod]
	public void AllowsBurstThenRefills()
	{
		var now = 0.0;
		var limiter = new RateLimiter( () => now );
		var connection = Guid.NewGuid();

		for ( var i = 0; i < 3; i++ )
			Assert.IsTrue( limiter.TryConsume( connection, "chat", 3, 1f ) );

		Assert.IsFalse( limiter.TryConsume( connection, "chat", 3, 1f ) );

		now += 0.34;
		Assert.IsTrue( limiter.TryConsume( connection, "chat", 3, 1f ) );
		Assert.IsFalse( limiter.TryConsume( connection, "chat", 3, 1f ) );
	}

	[TestMethod]
	public void BucketsAreIndependent()
	{
		var limiter = new RateLimiter( () => 0 );
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();

		Assert.IsTrue( limiter.TryConsume( a, "chat", 1, 1f ) );
		Assert.IsFalse( limiter.TryConsume( a, "chat", 1, 1f ) );
		Assert.IsTrue( limiter.TryConsume( a, "inventory", 1, 1f ) );
		Assert.IsTrue( limiter.TryConsume( b, "chat", 1, 1f ) );
	}

	[TestMethod]
	public void ForgetResetsConnection()
	{
		var limiter = new RateLimiter( () => 0 );
		var a = Guid.NewGuid();

		Assert.IsTrue( limiter.TryConsume( a, "chat", 1, 1f ) );
		limiter.Forget( a );
		Assert.IsTrue( limiter.TryConsume( a, "chat", 1, 1f ) );
	}

	[TestMethod]
	public void ZeroMaxAlwaysRefuses()
	{
		var limiter = new RateLimiter( () => 0 );
		Assert.IsFalse( limiter.TryConsume( Guid.NewGuid(), "chat", 0, 1f ) );
	}
}
