namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class MinimapOptionsTests
{
	[TestMethod]
	public void Default_HidesTheMinimapInANarrowEditor() =>
		Assert.AreEqual(MinimapVisibilityMode.Automatic, MinimapOptions.Default.Visibility);

	[TestMethod]
	public void RenderCharacters_IsOffByDefault_AndSetsTheCellAndTheLinePitch()
	{
		Assert.IsFalse(MinimapOptions.Default.RenderCharacters);
		Assert.AreEqual(1, MinimapOptions.Default.CellWidth);
		Assert.AreEqual(2, MinimapOptions.Default.LinePitch);

		var characters = new MinimapOptions { RenderCharacters = true, LineHeight = 3 };

		Assert.AreEqual(2, characters.CellWidth);
		Assert.AreEqual(4, characters.LinePitch, "The cell of a character has its own height, so the line height of blocks does not apply.");
		Assert.AreEqual(3, new MinimapOptions { LineHeight = 3 }.LinePitch);
	}

	[TestMethod]
	public void Side_IsRightByDefault_AndAnUndefinedSideThrows()
	{
		Assert.AreEqual(MinimapSideMode.Right, MinimapOptions.Default.Side);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new MinimapOptions { Side = (MinimapSideMode)7 });
	}

	[TestMethod]
	public void Size_IsProportionalByDefault_AndAnUndefinedModeThrows()
	{
		Assert.AreEqual(MinimapSizeMode.Proportional, MinimapOptions.Default.Size);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new MinimapOptions { Size = (MinimapSizeMode)7 });
	}

	[TestMethod]
	public void SliderVisibility_IsAlwaysByDefault_AndAnUndefinedModeThrows()
	{
		Assert.AreEqual(MinimapSliderVisibilityMode.Always, MinimapOptions.Default.SliderVisibility);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new MinimapOptions { SliderVisibility = (MinimapSliderVisibilityMode)7 });
	}

	[TestMethod]
	public void Visibility_AnUndefinedMode_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new MinimapOptions { Visibility = (MinimapVisibilityMode)7 });
}
