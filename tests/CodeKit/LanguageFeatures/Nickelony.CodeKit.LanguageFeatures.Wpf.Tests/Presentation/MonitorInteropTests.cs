using System.Windows;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>Covers the working area that the completion popup keeps clear of the taskbar with.</summary>
[TestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class MonitorInteropTests
{
	[TestMethod]
	public void GetWorkingArea_PointOnTheScreen_ReturnsTheBoundedWorkingAreaOfAMonitor()
	{
		Rect workingArea = MonitorInterop.GetWorkingArea(new Point(0.0, 0.0));

		// A monitor reports a working area of its own size at most, where the area that stands for no known limit is millions of pixels wide.
		Assert.IsGreaterThan(0.0, workingArea.Width);
		Assert.IsGreaterThan(0.0, workingArea.Height);
		Assert.IsLessThan(100000.0, workingArea.Width);
		Assert.IsLessThan(100000.0, workingArea.Height);
	}

	[TestMethod]
	public void GetWorkingArea_PointFarOutsideEveryMonitor_ReturnsTheWorkingAreaOfTheNearestMonitor()
	{
		Rect workingArea = MonitorInterop.GetWorkingArea(new Point(-500000.0, -500000.0));

		Assert.IsGreaterThan(0.0, workingArea.Width);
		Assert.IsLessThan(100000.0, workingArea.Width);
	}
}
