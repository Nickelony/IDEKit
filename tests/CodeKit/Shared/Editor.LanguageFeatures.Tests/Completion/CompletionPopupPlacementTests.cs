#if AVALONIA
using Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers where the completion popup sits against its line: the anchor, the visibility of the line, and, in WPF,
/// the flip and shift against a working area.
/// </summary>
[TestClass]
public sealed class CompletionPopupPlacementTests
{
#if !AVALONIA
	private static readonly Rect s_workingArea = Area(left: 0.0, top: 0.0, width: 1000.0, height: 800.0);
#endif // !AVALONIA
	private static readonly Rect s_visibleArea = Area(left: 0.0, top: 100.0, width: 400.0, height: 300.0);

#if !AVALONIA
	private static readonly Size s_popupSize = new(300.0, 200.0);
#endif // !AVALONIA

	[TestMethod]
	public void GetAnchor_SpansTheWholeLineInTheCoordinatesOfTheTextView()
	{
		Rect anchor = CompletionPopupPlacement.GetAnchor(
			lineTop: new Point(40.0, 100.0),
			lineBottom: new Point(40.0, 116.0),
			scrollOffset: new Vector(10.0, 60.0)
		);

		// A popup that flips above the anchor sits on the top of the line, so the anchor must hold the whole line instead of its bottom edge.
		Assert.AreEqual(Area(left: 30.0, top: 40.0, width: 1.0, height: 16.0), anchor);
	}

	[TestMethod]
	public void GetAnchor_LineWithoutHeight_KeepsAOneUnitHeight()
	{
		Rect anchor = CompletionPopupPlacement.GetAnchor(
			lineTop: new Point(0.0, 50.0),
			lineBottom: new Point(0.0, 50.0),
			scrollOffset: new Vector(0.0, 0.0)
		);

		Assert.AreEqual(1.0, anchor.Height);
	}

	[TestMethod]
	public void IsInView_LineInsideTheVisibleArea_IsTrue() => Assert.IsTrue(IsInView(top: 150.0, bottom: 166.0));

	[TestMethod]
	public void IsInView_OnlyTheBottomOfTheLineIsVisible_IsTrue() => Assert.IsTrue(IsInView(top: 90.0, bottom: 106.0));

	[TestMethod]
	public void IsInView_OnlyTheTopOfTheLineIsVisible_IsTrue() => Assert.IsTrue(IsInView(top: 395.0, bottom: 411.0));

	[TestMethod]
	public void IsInView_LineScrolledOutOfTheVisibleArea_IsFalse()
	{
		Assert.IsFalse(IsInView(top: 20.0, bottom: 36.0));
		Assert.IsFalse(IsInView(top: 520.0, bottom: 536.0));
	}

#if !AVALONIA
	[TestMethod]
	public void Place_FitsBelow_SitsBelowTheLineOnItsLeftEdge()
	{
		Point corner = Place(Line(left: 100.0, top: 200.0), s_popupSize, s_workingArea);
		Assert.AreEqual(new Point(100.0, 216.0), corner);
	}

	[TestMethod]
	public void Place_FillsTheSpaceBelowExactly_StaysBelow()
	{
		Point corner = Place(Line(left: 100.0, top: 584.0), s_popupSize, s_workingArea);
		Assert.AreEqual(new Point(100.0, 600.0), corner);
	}

	[TestMethod]
	public void Place_DoesNotFitBelow_SitsAboveTheLine()
	{
		Point corner = Place(Line(left: 100.0, top: 700.0), s_popupSize, s_workingArea);

		// The bottom of the popup meets the top of the line, so the line stays visible.
		Assert.AreEqual(new Point(100.0, 500.0), corner);
	}

	[TestMethod]
	public void Place_FitsNeitherBelowNorAbove_SitsAboveAndPinsToTheTopOfTheWorkingArea()
	{
		Point corner = Place(Line(left: 100.0, top: 150.0), new Size(300.0, 700.0), s_workingArea);
		Assert.AreEqual(new Point(100.0, 0.0), corner);
	}

	[TestMethod]
	public void Place_PassesTheRightEdge_ShiftsLeftToTheEdge()
	{
		Point corner = Place(Line(left: 900.0, top: 200.0), s_popupSize, s_workingArea);
		Assert.AreEqual(new Point(700.0, 216.0), corner);
	}

	[TestMethod]
	public void Place_WiderThanTheWorkingArea_PinsToTheLeftEdge()
	{
		Point corner = Place(Line(left: 100.0, top: 200.0), new Size(1200.0, 200.0), s_workingArea);
		Assert.AreEqual(0.0, corner.X);
	}

	[TestMethod]
	public void Place_AnchorLeftOfTheWorkingArea_PinsToTheLeftEdge()
	{
		Point corner = Place(Line(left: -50.0, top: 200.0), s_popupSize, s_workingArea);
		Assert.AreEqual(0.0, corner.X);
	}

	[TestMethod]
	public void Place_WorkingAreaOfASecondMonitorLeftOfTheOrigin_UsesItsOwnEdges()
	{
		Rect secondMonitor = Area(left: -1920.0, top: -200.0, width: 1920.0, height: 1040.0);
		var size = new Size(400.0, 300.0);

		Point flipped = Place(Line(left: -500.0, top: 780.0), size, secondMonitor);
		Point shifted = Place(Line(left: -100.0, top: 100.0), size, secondMonitor);

		Assert.AreEqual(new Point(-500.0, 480.0), flipped);
		Assert.AreEqual(new Point(-400.0, 116.0), shifted);
	}
#endif // !AVALONIA

	private static bool IsInView(double top, double bottom) =>
		CompletionPopupPlacement.IsInView(lineTop: new Point(5.0, top), lineBottom: new Point(5.0, bottom), visibleArea: s_visibleArea);

#if !AVALONIA
	private static Point Place(Rect anchor, Size popupSize, Rect workingArea) => CompletionPopupPlacement.Place(anchor, popupSize, workingArea);
#endif // !AVALONIA

#if !AVALONIA
	// The line of a sixteen-unit height that holds the start of the replaced text.
	private static Rect Line(double left, double top) => Area(left, top, width: 1.0, height: 16.0);
#endif // !AVALONIA

	private static Rect Area(double left, double top, double width, double height) => new(x: left, y: top, width, height);
}
