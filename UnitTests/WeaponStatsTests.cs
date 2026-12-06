using Nexus.Player;

namespace Nexus.Tests;

[TestClass]
public class WeaponStatsTests
{
	[TestMethod]
	public void ParsesTimedSoundsSortedByDelay()
	{
		var sounds = WeaponStats.ParseTimedSounds( "0.6:b.sound; 0:a.sound" );

		Assert.AreEqual( 2, sounds.Count );
		Assert.AreEqual( 0f, sounds[0].Seconds );
		Assert.AreEqual( "a.sound", sounds[0].Sound );
		Assert.AreEqual( 0.6f, sounds[1].Seconds, 0.0001f );
		Assert.AreEqual( "b.sound", sounds[1].Sound );
	}

	[TestMethod]
	public void SkipsMalformedTimedSounds()
	{
		var sounds = WeaponStats.ParseTimedSounds( "nodelay.sound;x:a.sound;-1:b.sound;0.5:;1:c.sound" );

		Assert.AreEqual( 1, sounds.Count );
		Assert.AreEqual( "c.sound", sounds[0].Sound );
		Assert.AreEqual( 0, WeaponStats.ParseTimedSounds( null ).Count );
		Assert.AreEqual( 0, WeaponStats.ParseTimedSounds( "  " ).Count );
	}

	[TestMethod]
	public void ParsesColorWithOptionalAlpha()
	{
		var rgb = WeaponStats.ParseColor( "0.5, 0.25, 1" );
		Assert.IsNotNull( rgb );
		Assert.AreEqual( 0.5f, rgb.Value.r, 0.0001f );
		Assert.AreEqual( 0.25f, rgb.Value.g, 0.0001f );
		Assert.AreEqual( 1f, rgb.Value.b, 0.0001f );
		Assert.AreEqual( 1f, rgb.Value.a, 0.0001f );

		var rgba = WeaponStats.ParseColor( "0,0,0,0.5" );
		Assert.AreEqual( 0.5f, rgba.Value.a, 0.0001f );
	}

	[TestMethod]
	public void RejectsMalformedColor()
	{
		Assert.IsNull( WeaponStats.ParseColor( null ) );
		Assert.IsNull( WeaponStats.ParseColor( "1,1" ) );
		Assert.IsNull( WeaponStats.ParseColor( "1,1,1,1,1" ) );
		Assert.IsNull( WeaponStats.ParseColor( "1,red,1" ) );
	}
}
