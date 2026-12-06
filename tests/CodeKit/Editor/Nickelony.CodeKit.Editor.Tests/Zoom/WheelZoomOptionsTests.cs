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
	[DataRow(0.0)]
	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	[DataRow(double.NegativeInfinity)]
	public void EachSize_ThatIsNotFiniteAndPositive_Throws(double value)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WheelZoomOptions { MinFontSize = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WheelZoomOptions { MaxFontSize = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WheelZoomOptions { FontSizeStep = value });
	}

	[TestMethod]
	public void Zoom_AMinimumAboveTheMaximum_PinsASizeBetweenThem()
	{
		var options = new WheelZoomOptions { MinFontSize = 20.0, MaxFontSize = 10.0 };

		Assert.AreEqual(15.0, options.Zoom(15.0, 3));
		Assert.AreEqual(15.0, options.Zoom(15.0, -3));
	}

	[TestMethod]
	public void Default_HasStepsOfOnePointBetweenSixAndSeventyTwo()
	{
		Assert.AreEqual(1.0, WheelZoomOptions.Default.FontSizeStep);
		Assert.AreEqual(6.0, WheelZoomOptions.Default.MinFontSize);
		Assert.AreEqual(72.0, WheelZoomOptions.Default.MaxFontSize);
	}
}
