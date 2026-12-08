#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia.Tests;

#else
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nickelony.Toolkit.DragAndDrop.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the size of the window of the drag preview, which must be the size of its content and no larger.
/// </summary>
[STATestClass]
[DoNotParallelize]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DragPreviewSizeTests
{
#if !AVALONIA
	private const int PerMonitorV2Context = -4;
#endif // AVALONIA

	private const string LongLabel = "A much longer label that goes on and on for the drag of a whole folder of files";

	private static DragPreviewPresenter CreatePresenter()
	{
		return new DragPreviewPresenter(
			(object handle, out double x, out double y) =>
			{
				x = 100.0;
				y = 100.0;

				return true;
			}
		);
	}

	// The size of the window in device-independent units, and the number of device pixels in one of them.
	private static (double Width, double Height, double Scale) ReadWindow(DragPreviewPresenter presenter)
	{
		var window = (Window)presenter.Handle!;

#if AVALONIA
		return (window.ClientSize.Width, window.ClientSize.Height, window.RenderScaling);
#else
		return (window.ActualWidth, window.ActualHeight, VisualTreeHelper.GetDpi(window).DpiScaleX);
#endif // AVALONIA
	}

	private static void AssertWindowFitsContent(DragPreviewPresenter presenter, string when)
	{
		(double width, double height, double scale) = ReadWindow(presenter);
		DragPreview preview = presenter.Preview!;

		// A window has whole device pixels, so it can differ from the content by less than one.
		double pixel = 1.0 / scale;

		Assert.IsGreaterThan(0.0, preview.DesiredSize.Width, when);
		Assert.AreEqual(expected: preview.DesiredSize.Width, actual: width, delta: pixel, message: $"The window is as wide as its content {when}.");
		Assert.AreEqual(expected: preview.DesiredSize.Height, actual: height, delta: pixel, message: $"The window is as high as its content {when}.");

		Assert.AreEqual(
			expected: preview.DesiredSize.Height,
			actual: DragPreviewPresenter.ShownHeight,
			delta: pixel,
			message: $"The shown height is the height of the content {when}."
		);
	}

#if !AVALONIA
	// The host of a Per-Monitor-V2 application, such as TombIDE and the WPF sample, creates its windows in a thread of that kind, and the window then
	// reads another minimum size than in a system-aware thread, which the test host is.
	[TestMethod]
	[DataRow("a")]
	[DataRow("3 items")]
	[DataRow(LongLabel)]
	public void TheWindowOfAShownPreview_IsTheSizeOfItsContent_InAPerMonitorV2Thread(string label)
	{
		IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(PerMonitorV2Context));

		if (previous == IntPtr.Zero)
			Assert.Inconclusive("The system gives the thread no Per-Monitor-V2 awareness.");

		try
		{
			ShowAndAssertSize(label);
		}
		finally
		{
			_ = SetThreadDpiAwarenessContext(previous);
		}
	}

	[DllImport("user32.dll")]
	private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
#endif // AVALONIA

	[TestMethod]
	[DataRow("a")]
	[DataRow("3 items")]
	[DataRow(LongLabel)]
	public void TheWindowOfAShownPreview_IsTheSizeOfItsContent_ForALabelOfAnyLength(string label) => ShowAndAssertSize(label);

	private static void ShowAndAssertSize(string label)
	{
		DragPreviewPresenter presenter = CreatePresenter();

		try
		{
			presenter.Show(owner: new Border(), model: new DragPreviewModel([], label));

			AssertWindowFitsContent(presenter, "right after it is shown");

			DispatcherTestHelpers.PumpUntilIdle();

			AssertWindowFitsContent(presenter, "after the first render");

			presenter.Move();

			AssertWindowFitsContent(presenter, "after it moved");
		}
		finally
		{
			presenter.Dispose();
		}
	}
}
