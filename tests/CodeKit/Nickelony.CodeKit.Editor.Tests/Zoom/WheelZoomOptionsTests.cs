namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class WheelZoomOptionsTests
{
	[TestMethod]
	public void Zoom_MovesTheSizeByTheStepForEachNotch()
	{
		var options = new WheelZoomOptions { FontSizeStep = 2.0 };

		Assert.AreEqual(18.0, options.Zoom(14.0, 2));
		Assert.AreEqual(10.0, options.Zoom(14.0, -2));
		Assert.AreEqual(14.0, options.Zoom(14.0, 0));
	}

	[TestMethod]
	public void Zoom_StopsAtTheBounds()
	{
		var options = new WheelZoomOptions { MinFontSize = 8.0, MaxFontSize = 20.0 };

		Assert.AreEqual(20.0, options.Zoom(19.0, 5));
		Assert.AreEqual(8.0, options.Zoom(9.0, -5));
	}

	[TestMethod]
	public void Zoom_ASizeBeyondTheBounds_NeverMovesFurtherOutAndComesBackByTheStep()
	{
		var options = new WheelZoomOptions { MinFontSize = 8.0, MaxFontSize = 20.0 };

		Assert.AreEqual(30.0, options.Zoom(30.0, 1));
		Assert.AreEqual(29.0, options.Zoom(30.0, -1));
		Assert.AreEqual(4.0, options.Zoom(4.0, -1));
		Assert.AreEqual(5.0, options.Zoom(4.0, 1));
	}

	[TestMethod]
	public void Default_HasStepsOfOnePointBetweenSixAndSeventyTwo()
	{
		Assert.AreEqual(1.0, WheelZoomOptions.Default.FontSizeStep);
		Assert.AreEqual(6.0, WheelZoomOptions.Default.MinFontSize);
		Assert.AreEqual(72.0, WheelZoomOptions.Default.MaxFontSize);
	}
}
