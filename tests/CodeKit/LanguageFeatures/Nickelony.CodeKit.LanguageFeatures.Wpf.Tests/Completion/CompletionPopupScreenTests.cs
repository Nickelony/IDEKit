using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPopupTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers where the completion popup lands on the screen: below its line, above it near the bottom of the working area,
/// and left of the right edge.
/// </summary>
/// <remarks>
/// The tests move the host window against the working area of its monitor, so they run on a desktop. Sizes and positions
/// are device pixels, the unit in which the placement callback of the toolkit works.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
[DoNotParallelize]
public sealed class CompletionPopupScreenTests
{
	private static readonly Size s_popupSize = new(300.0, 200.0);

	[TestMethod]
	public void Placement_LineNearTheTopOfTheWorkingArea_SitsBelowTheLine()
	{
		using ShownPopup shown = Show();

		(_, Rect anchorOnScreen) = MoveLine(shown, fromTop: 20.0);

		CustomPopupPlacement placement = Place(shown, anchorOnScreen);

		Assert.AreEqual(expected: anchorOnScreen.Height, actual: placement.Point.Y, delta: 0.5, message: "The popup meets the bottom of the line.");
		Assert.AreEqual(0.0, placement.Point.X, 0.5);
	}

	[TestMethod]
	public void Placement_LineNearTheBottomOfTheWorkingArea_SitsAboveTheLine()
	{
		using ShownPopup shown = Show();

		(_, Rect anchorOnScreen) = MoveLine(shown, fromBottom: 30.0);

		CustomPopupPlacement placement = Place(shown, anchorOnScreen);

		Assert.AreEqual(
			expected: -s_popupSize.Height,
			actual: placement.Point.Y,
			delta: 0.5,
			message: "The popup ends where the line starts, so it never covers the line."
		);
	}

	[TestMethod]
	public void Placement_LineNearTheRightEdgeOfTheWorkingArea_ShiftsThePopupLeftOfTheEdge()
	{
		using ShownPopup shown = Show();

		(Rect workingArea, Rect anchorOnScreen) = MoveLine(shown, fromTop: 20.0, fromRight: 50.0);

		CustomPopupPlacement placement = Place(shown, anchorOnScreen);

		Assert.AreEqual(workingArea.Right - s_popupSize.Width, anchorOnScreen.Left + placement.Point.X, 0.5);
	}

	[TestMethod]
	public void Show_LineNearTheBottomOfTheWorkingArea_ThePopupOnTheScreenEndsAboveTheLine()
	{
		using ShownPopup shown = Show();

		// The window sits in the open, where the popup has room below its line.
		Rect lineOnScreen = GetLineOnScreen(shown);
		DispatcherTestHelpers.PumpUntil(() => GetFrameOnScreen(shown.Popup).Top >= lineOnScreen.Bottom - 1.0);

		(Rect workingArea, Rect anchorOnScreen) = MoveLine(shown, fromBottom: 10.0);

		// The move of the window makes the popup place itself again, now against the bottom of the working area.
		Rect popupOnScreen = default;
		DispatcherTestHelpers.PumpUntil(() => (popupOnScreen = GetFrameOnScreen(shown.Popup)).Bottom <= anchorOnScreen.Top + 1.0);

		Assert.IsGreaterThanOrEqualTo(workingArea.Top, popupOnScreen.Top);
		Assert.IsLessThanOrEqualTo(workingArea.Bottom, popupOnScreen.Bottom);
	}

	private static CustomPopupPlacement Place(ShownPopup shown, Rect anchorOnScreen)
	{
		CustomPopupPlacement[] placements = shown.Popup.Popup.CustomPopupPlacementCallback(s_popupSize, anchorOnScreen.Size, default);

		Assert.HasCount(1, placements);

		return placements[0];
	}

	// Moves the host window so that the line of the popup is the given number of device pixels from an edge of the working area of its monitor.
	private static (Rect WorkingArea, Rect AnchorOnScreen) MoveLine(
		ShownPopup shown,
		double? fromTop = null,
		double? fromBottom = null,
		double? fromRight = null
	)
	{
		TextView textView = shown.Editor.TextArea.TextView;
		PresentationSource source = PresentationSource.FromVisual(textView) ?? throw new InvalidOperationException("The editor is not shown.");

		double toDipX = source.CompositionTarget.TransformFromDevice.M11;
		double toDipY = source.CompositionTarget.TransformFromDevice.M22;

		Rect anchorInView = shown.Popup.Popup.PlacementRectangle;

		var anchorSize = new Size(anchorInView.Width / toDipX, anchorInView.Height / toDipY);

		Point anchorCorner = textView.PointToScreen(anchorInView.TopLeft);
		Rect workingArea = MonitorInterop.GetWorkingArea(anchorCorner);

		double moveX = 0.0;
		double moveY = 0.0;

		if (fromTop is { } top)
			moveY = workingArea.Top + top - anchorCorner.Y;

		if (fromBottom is { } bottom)
			moveY = workingArea.Bottom - bottom - anchorSize.Height - anchorCorner.Y;

		if (fromRight is { } right)
			moveX = workingArea.Right - right - anchorCorner.X;

		shown.HostWindow.Top += moveY * toDipY;
		shown.HostWindow.Left += moveX * toDipX;

		DispatcherTestHelpers.PumpUntilIdle();

		return (workingArea, new Rect(textView.PointToScreen(anchorInView.TopLeft), anchorSize));
	}

	private static Rect GetLineOnScreen(ShownPopup shown)
	{
		TextView textView = shown.Editor.TextArea.TextView;
		Matrix fromDevice = PresentationSource.FromVisual(textView)!.CompositionTarget.TransformFromDevice;
		Rect anchorInView = shown.Popup.Popup.PlacementRectangle;

		return new Rect(
			textView.PointToScreen(anchorInView.TopLeft),
			new Size(anchorInView.Width / fromDevice.M11, anchorInView.Height / fromDevice.M22)
		);
	}

	private static Rect GetFrameOnScreen(CompletionPopup popup)
	{
		PresentationSource source = PresentationSource.FromVisual(popup.Frame) ?? throw new InvalidOperationException("The popup is not shown.");
		Matrix toDevice = source.CompositionTarget.TransformToDevice;

		return new Rect(
			popup.Frame.PointToScreen(new Point(0.0, 0.0)),
			new Size(popup.Frame.ActualWidth * toDevice.M11, popup.Frame.ActualHeight * toDevice.M22)
		);
	}
}
