using Nexus.Player;

namespace Nexus.Tests;

[TestClass]
public class FallDamageTrackerTests
{
	const float Gravity = 800f;
	const double Step = 0.05;

	double now;
	FallDamageSettings settings;
	FallDamageTracker tracker;
	readonly Guid player = Guid.NewGuid();

	[TestInitialize]
	public void Setup()
	{
		now = 0;
		settings = new FallDamageSettings();
		tracker = new FallDamageTracker( () => settings, () => now );
	}

	/// <summary>
	/// Drop the player from <paramref name="height"/> onto the ground at z = 0, then stand still. Returns the first impact reported.
	/// </summary>
	float? Drop( float height, bool exempt = false )
	{
		float? impact = null;
		var z = height;
		var speed = 0f;

		tracker.Sample( player, new Vector3( 0, 0, z ), exempt );
		while ( z > 0f )
		{
			now += Step;
			speed += Gravity * (float)Step;
			z = MathF.Max( 0f, z - speed * (float)Step );
			impact ??= tracker.Sample( player, new Vector3( 0, 0, z ), exempt );
		}

		for ( var i = 0; i < 6; i++ )
		{
			now += Step;
			impact ??= tracker.Sample( player, Vector3.Zero, exempt );
		}

		return impact;
	}

	[TestMethod]
	public void SmallDropsAndJumpsAreSafe()
	{
		Assert.IsNull( Drop( 60f ) );
		Assert.IsNull( Drop( 150f ) );
	}

	[TestMethod]
	public void HighDropReportsImpactSpeed()
	{
		var impact = Drop( 400f );
		Assert.IsNotNull( impact );
		Assert.IsTrue( impact > 700f && impact < 900f, $"impact {impact}" );
	}

	[TestMethod]
	public void DamageScalesBetweenSafeAndFatal()
	{
		Assert.AreEqual( 0f, FallDamageTracker.DamageFor( 500f, settings ) );
		Assert.AreEqual( 50f, FallDamageTracker.DamageFor( (settings.SafeSpeed + settings.FatalSpeed) / 2f, settings ), 0.01f );
		Assert.AreEqual( 100f, FallDamageTracker.DamageFor( 5000f, settings ) );
	}

	[TestMethod]
	public void ExemptPlayersAndHostPlacementsNeverHurt()
	{
		Assert.IsNull( Drop( 600f, exempt: true ) );

		tracker.Exempt( player );
		Assert.IsNull( Drop( 300f ) ); // lands within the grace period
	}

	[TestMethod]
	public void TeleportIsNotAFall()
	{
		tracker.Sample( player, new Vector3( 0, 0, 2000 ), false );
		now += Step;
		Assert.IsNull( tracker.Sample( player, Vector3.Zero, false ) );
		for ( var i = 0; i < 6; i++ )
		{
			now += Step;
			Assert.IsNull( tracker.Sample( player, Vector3.Zero, false ) );
		}
	}

	[TestMethod]
	public void RepeatedPositionDuringFallIsNotALanding()
	{
		tracker.Sample( player, new Vector3( 0, 0, 1000 ), false );
		now += Step;
		tracker.Sample( player, new Vector3( 0, 0, 960 ), false ); // 800 u/s down
		now += Step;
		Assert.IsNull( tracker.Sample( player, new Vector3( 0, 0, 960 ), false ) ); // one stale network update
		now += Step;
		Assert.IsNull( tracker.Sample( player, new Vector3( 0, 0, 880 ), false ) ); // still falling
	}

	[TestMethod]
	public void DisabledNeverReports()
	{
		settings.Enabled = false;
		Assert.IsNull( Drop( 800f ) );
	}
}
