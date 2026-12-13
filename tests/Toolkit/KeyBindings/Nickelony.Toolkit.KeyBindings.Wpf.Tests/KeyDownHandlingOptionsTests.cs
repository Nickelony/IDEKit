namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>
/// Pins the <see cref="KeyDownHandlingOptions"/> defaults: the auto-repeat and AltGr strokes are filtered,
/// and a consumed press consumes its repeats.
/// </summary>
[TestClass]
public sealed class KeyDownHandlingOptionsTests
{
	[TestMethod]
	public void Default_IgnoresAutoRepeatAndAltGrAndConsumesTheRepeatOfAConsumedPress()
	{
		Assert.IsTrue(KeyDownHandlingOptions.Default.IgnoreAutoRepeat);
		Assert.IsTrue(KeyDownHandlingOptions.Default.IgnoreAltGr);
		Assert.IsTrue(KeyDownHandlingOptions.Default.ConsumeRepeatOfConsumedPress);
	}

	[TestMethod]
	public void Default_DoesNotMatchADeadKeyByCharacter() => Assert.IsFalse(KeyDownHandlingOptions.Default.MatchDeadKeyByCharacter);
}
