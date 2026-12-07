namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class MinimapOptionsTests
{
	[TestMethod]
	public void Default_HidesTheMinimapInANarrowEditor() =>
		Assert.AreEqual(MinimapVisibilityMode.Automatic, MinimapOptions.Default.Visibility);

	[TestMethod]
	public void Visibility_AnUndefinedMode_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new MinimapOptions { Visibility = (MinimapVisibilityMode)7 });
}
