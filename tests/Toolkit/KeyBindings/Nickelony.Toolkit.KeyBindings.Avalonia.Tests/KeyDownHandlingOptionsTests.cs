namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

/// <summary>Pins the <see cref="KeyDownHandlingOptions"/> defaults: AltGr strokes are filtered, as they are by the WPF options.</summary>
[TestClass]
public sealed class KeyDownHandlingOptionsTests
{
	[TestMethod]
	public void Default_IgnoresAltGr() => Assert.IsTrue(KeyDownHandlingOptions.Default.IgnoreAltGr);

	[TestMethod]
	public void NewInstance_IgnoresAltGr() => Assert.IsTrue(new KeyDownHandlingOptions().IgnoreAltGr);

	[TestMethod]
	public void IgnoreAltGr_SetToFalse_IsKept() => Assert.IsFalse(new KeyDownHandlingOptions { IgnoreAltGr = false }.IgnoreAltGr);
}
