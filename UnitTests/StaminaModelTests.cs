using Nexus.Player;

namespace Nexus.Tests;

[TestClass]
public class StaminaModelTests
{
	static StaminaModel Create() => new()
	{
		Max = 100f,
		SprintDrainPerSecond = 10f,
		JumpCost = 20f,
		RegenPerSecond = 20f,
		RegenDelay = 1f,
		RecoverThreshold = 0.3f
	};

	[TestMethod]
	public void StartsFull()
	{
		var stamina = Create();
		Assert.AreEqual( 1f, stamina.Fraction );
		Assert.IsTrue( stamina.CanSprint );
		Assert.IsTrue( stamina.CanJump );
	}

	[TestMethod]
	public void SprintDrainsThenRestRefillsAfterDelay()
	{
		var stamina = Create();
		stamina.Tick( 3f, sprinting: true );
		Assert.AreEqual( 70f, stamina.Value, 0.01f );

		stamina.Tick( 0.5f, sprinting: false ); // still within the regen delay
		Assert.AreEqual( 70f, stamina.Value, 0.01f );

		stamina.Tick( 0.5f, sprinting: false ); // delay reached
		stamina.Tick( 1f, sprinting: false );
		Assert.IsTrue( stamina.Value > 85f );
	}

	[TestMethod]
	public void EmptyingWindsUntilThreshold()
	{
		var stamina = Create();
		stamina.Tick( 11f, sprinting: true );
		Assert.AreEqual( 0f, stamina.Value );
		Assert.IsTrue( stamina.IsWinded );
		Assert.IsFalse( stamina.CanSprint );

		stamina.Tick( 0.5f, sprinting: true ); // winded: holding sprint only rests
		stamina.Tick( 1f, sprinting: false ); // regen delay reached → 20
		Assert.IsTrue( stamina.IsWinded );

		stamina.Tick( 1.5f, sprinting: false ); // 20/s → back above 30
		Assert.IsFalse( stamina.IsWinded );
		Assert.IsTrue( stamina.CanSprint );
	}

	[TestMethod]
	public void JumpCostsAndIsRefusedWhenTooTired()
	{
		var stamina = Create();
		for ( var i = 0; i < 5; i++ )
			Assert.IsTrue( stamina.TryJump() );

		Assert.AreEqual( 0f, stamina.Value, 0.01f );
		Assert.IsFalse( stamina.CanJump );
		Assert.IsFalse( stamina.TryJump() );
		Assert.AreEqual( 0f, stamina.Value, 0.01f );
	}

	[TestMethod]
	public void RefillRestoresEverything()
	{
		var stamina = Create();
		stamina.Tick( 20f, sprinting: true );
		stamina.Refill();
		Assert.AreEqual( 1f, stamina.Fraction );
		Assert.IsFalse( stamina.IsWinded );
	}
}
