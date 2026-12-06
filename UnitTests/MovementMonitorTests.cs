using Nexus.Player;

namespace Nexus.Tests;

[TestClass]
public class MovementMonitorTests
{
	double now;
	MovementSettings settings;
	MovementMonitor monitor;
	readonly Guid player = Guid.NewGuid();

	[TestInitialize]
	public void Setup()
	{
		now = 0;
		settings = new MovementSettings();
		monitor = new MovementMonitor( () => settings, () => now );
	}

	MovementViolation Step( double seconds, Vector3 position, bool exempt = false )
	{
		now += seconds;
		return monitor.Sample( player, position, exempt );
	}

	[TestMethod]
	public void RunningIsFine()
	{
		Assert.IsNull( Step( 0, Vector3.Zero ) );
		Assert.IsNull( Step( 0.5, new Vector3( 160, 0, 0 ) ) ); // 320 u/s
		Assert.IsNull( Step( 0.5, new Vector3( 160, 0, -400 ) ) ); // falling is never checked
	}

	[TestMethod]
	public void FlagsSpeedRiseAndTeleport()
	{
		settings.AlertCooldownSeconds = 0;
		Step( 0, Vector3.Zero );
		Assert.AreEqual( "speed", Step( 0.5, new Vector3( 500, 0, 0 ) )?.Kind );
		Assert.AreEqual( "rise", Step( 0.5, new Vector3( 500, 0, 400 ) )?.Kind );
		Assert.AreEqual( "teleport", Step( 0.5, new Vector3( 3000, 0, 400 ) )?.Kind );
	}

	[TestMethod]
	public void HostMovesAndExemptStatesAreIgnored()
	{
		Step( 0, Vector3.Zero );
		monitor.Exempt( player );
		Assert.IsNull( Step( 0.5, new Vector3( 5000, 0, 0 ) ) );
		Assert.IsNull( Step( 5, new Vector3( 5100, 0, 0 ) ) );
		Assert.IsNull( Step( 0.5, new Vector3( 9000, 0, 0 ), exempt: true ) );
		Assert.IsNull( Step( 0.5, new Vector3( 9100, 0, 0 ) ) );
	}

	[TestMethod]
	public void CooldownSuppressesRepeatedAlerts()
	{
		settings.AlertCooldownSeconds = 1.2f;
		Step( 0, Vector3.Zero );
		Assert.IsNotNull( Step( 0.5, new Vector3( 500, 0, 0 ) ) );
		Assert.IsNull( Step( 0.5, new Vector3( 1000, 0, 0 ) ) );
		Assert.IsNull( Step( 0.5, new Vector3( 1500, 0, 0 ) ) );

		var next = Step( 0.5, new Vector3( 2000, 0, 0 ) );
		Assert.AreEqual( "speed", next?.Kind );
		Assert.AreEqual( 2, next?.Suppressed );
	}

	[TestMethod]
	public void DisabledChecksReportNothing()
	{
		settings.Enabled = false;
		Step( 0, Vector3.Zero );
		Assert.IsNull( Step( 0.5, new Vector3( 5000, 0, 0 ) ) );
	}
}
