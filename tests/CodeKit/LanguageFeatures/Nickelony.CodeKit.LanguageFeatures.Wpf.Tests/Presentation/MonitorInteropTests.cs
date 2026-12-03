using System.Windows;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>Covers the work area that the completion popup keeps clear of the taskbar with.</summary>
[TestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class MonitorInteropTests
{
	[TestMethod]
	public void GetWorkArea_PointOnTheScreen_ReturnsTheBoundedWorkAreaOfAMonitor()
	{
		Rect workArea = MonitorInterop.GetWorkingArea(new Point(0.0, 0.0));

		// A monitor reports a work area of its own size at most, where the area that stands for no known limit is millions of pixels wide.
		Assert.IsGreaterThan(0.0, workArea.Width);
		Assert.IsGreaterThan(0.0, workArea.Height);
		Assert.IsLessThan(100000.0, workArea.Width);
		Assert.IsLessThan(100000.0, workArea.Height);
	}

	[TestMethod]
	public void GetWorkArea_PointFarOutsideEveryMonitor_ReturnsTheWorkAreaOfTheNearestMonitor()
	{
		Rect workArea = MonitorInterop.GetWorkingArea(new Point(-500000.0, -500000.0));

		Assert.IsGreaterThan(0.0, workArea.Width);
		Assert.IsLessThan(100000.0, workArea.Width);
	}
}
