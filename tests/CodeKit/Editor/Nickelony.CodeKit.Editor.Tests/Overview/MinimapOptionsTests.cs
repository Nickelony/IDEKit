namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class MinimapOptionsTests
{
	[TestMethod]
	public void Default_HidesTheMinimapInANarrowEditor() =>
		Assert.AreEqual(MinimapVisibilityMode.Automatic, MinimapOptions.Default.Visibility);

	[TestMethod]
	public void RenderCharacters_IsOffByDefault_AndChangesNeitherTheWidthNorTheLinePitch()
	{
		Assert.IsFalse(MinimapOptions.Default.RenderCharacters);
		Assert.AreEqual(120.0, MinimapOptions.Default.Width);
		Assert.AreEqual(2.0, MinimapOptions.Default.LinePitch);

		var characters = new MinimapOptions { RenderCharacters = true, LineHeight = 3 };
		var blocks = new MinimapOptions { LineHeight = 3 };

		Assert.AreEqual(blocks.Width, characters.Width, "A cell is as wide with characters as without.");
		Assert.AreEqual(blocks.LinePitch, characters.LinePitch, "The line height of the options applies to characters too.");
		Assert.AreEqual(3.0, characters.LinePitch);
	}

	[TestMethod]
	[DataRow(0.5)]
	[DataRow(0.75)]
	[DataRow(1.0)]
	[DataRow(2.25)]
	[DataRow(3.0)]
	public void Scale_AcceptsAnyValueFromAHalfToThree_AndSetsTheWidthAndThePitch(double scale)
	{
		var options = new MinimapOptions { Scale = scale, MaxColumns = 80, LineHeight = 3 };

		Assert.AreEqual(scale, options.Scale);
		Assert.AreEqual(80 * scale, options.Width);
		Assert.AreEqual(3 * scale, options.LinePitch);
	}

	[TestMethod]
	public void Scale_IsOneByDefault()
	{
		Assert.AreEqual(1.0, MinimapOptions.Default.Scale);
		Assert.AreEqual(1.0, new MinimapOptions().Scale);
	}

	[TestMethod]
	[DataRow(0.49)]
	[DataRow(3.01)]
	[DataRow(0.0)]
	[DataRow(-1.0)]
	[DataRow(4.0)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	[DataRow(double.NegativeInfinity)]
	public void Scale_OutsideTheRangeOrNotFinite_Throws(double scale) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new MinimapOptions { Scale = scale });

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
