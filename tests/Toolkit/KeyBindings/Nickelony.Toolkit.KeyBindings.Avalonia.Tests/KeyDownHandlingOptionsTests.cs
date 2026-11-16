namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

/// <summary>
/// Pins the <see cref="KeyDownHandlingOptions"/> defaults: AltGr strokes are filtered and a consumed press
/// consumes its repeats, as the WPF options do.
/// </summary>
[TestClass]
public sealed class KeyDownHandlingOptionsTests
{
	[TestMethod]
	public void Default_IgnoresAltGr() => Assert.IsTrue(KeyDownHandlingOptions.Default.IgnoreAltGr);

	[TestMethod]
	public void NewInstance_IgnoresAltGr() => Assert.IsTrue(new KeyDownHandlingOptions().IgnoreAltGr);

	[TestMethod]
	public void Default_ConsumesTheRepeatOfAConsumedPress() => Assert.IsTrue(KeyDownHandlingOptions.Default.ConsumeRepeatOfConsumedPress);

	[TestMethod]
	public void IgnoreAltGr_SetToFalse_IsKept() => Assert.IsFalse(new KeyDownHandlingOptions { IgnoreAltGr = false }.IgnoreAltGr);
}
