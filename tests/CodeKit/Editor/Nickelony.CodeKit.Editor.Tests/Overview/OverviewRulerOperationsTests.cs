namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class OverviewRulerOperationsTests
{
	// One hundred lines of 20 units each, so the document is 2000 units high.
	private static double Top(int lineNumber) => (lineNumber - 1) * 20.0;

	[TestMethod]
	public void MapMarks_PlacesEachMarkAtItsFractionOfTheRuler()
	{
		IReadOnlyList<OverviewBand> bands = OverviewRulerOperations.MapMarks(
			lineNumbers: [1, 51],
			lineCount: 100,
			getVisualTop: Top,
			documentHeight: 2000.0,
			rulerHeight: 200.0,
			minMarkHeight: 2.0
		);

		Assert.AreSequenceEqual([new OverviewBand(0.0, 2.0), new OverviewBand(100.0, 2.0)], bands);
	}

	[TestMethod]
	public void MapMarks_MergesMarksThatTouchOrOverlapIntoOneBand()
	{
		// A line is two units of the ruler, so the first three marks of four units each share one band and the last one stands alone.
		IReadOnlyList<OverviewBand> bands = OverviewRulerOperations.MapMarks(
			lineNumbers: [3, 1, 2, 90],
			lineCount: 100,
			getVisualTop: Top,
			documentHeight: 2000.0,
			rulerHeight: 200.0,
			minMarkHeight: 4.0
		);

		Assert.HasCount(2, bands);
		Assert.AreEqual(0.0, bands[0].Top);
		Assert.AreEqual(8.0, bands[0].Height, 0.0001);
	}

	[TestMethod]
	public void MapMarks_OfManyMarks_HoldsNoMoreBandsThanTheRulerFits()
	{
		List<int> lines = [.. Enumerable.Range(1, 100)];

		IReadOnlyList<OverviewBand> bands = OverviewRulerOperations.MapMarks(
			lineNumbers: lines,
			lineCount: 100,
			getVisualTop: Top,
			documentHeight: 2000.0,
			rulerHeight: 50.0,
			minMarkHeight: 5.0
		);

		Assert.IsLessThanOrEqualTo(10, bands.Count);
	}

	[TestMethod]
	public void MapMarks_IgnoresLinesOutsideTheDocument()
	{
		Assert.IsEmpty(
			OverviewRulerOperations.MapMarks(
				lineNumbers: [0, -3, 101],
				lineCount: 100,
				getVisualTop: Top,
				documentHeight: 2000.0,
				rulerHeight: 200.0,
				minMarkHeight: 2.0
			)
		);
	}

	[TestMethod]
	public void MapMarks_OfAFoldedRegion_PutsEveryFoldedLineAtTheTopOfTheLineThatShowsIt()
	{
		// Lines 11 to 20 are folded into line 10, so their visual top is the top of line 10 and the document is 1800 units high.
		static double FoldedTop(int lineNumber)
		{
			return lineNumber <= 10 ? (lineNumber - 1) * 20.0
				: lineNumber <= 20 ? 180.0
				: (lineNumber - 11) * 20.0;
		}

		IReadOnlyList<OverviewBand> bands = OverviewRulerOperations.MapMarks(
			lineNumbers: [12, 15, 20],
			lineCount: 100,
			getVisualTop: FoldedTop,
			documentHeight: 1800.0,
			rulerHeight: 180.0,
			minMarkHeight: 2.0
		);

		Assert.AreSequenceEqual([new OverviewBand(18.0, 2.0)], bands);
	}

	[TestMethod]
	public void GetViewportBand_IsTheFractionOfTheDocumentThatTheViewportHolds()
	{
		OverviewBand band = OverviewRulerOperations.GetViewportBand(
			scrollOffset: 500.0,
			viewportHeight: 400.0,
			documentHeight: 2000.0,
			rulerHeight: 200.0,
			minBandHeight: 4.0
		);

		Assert.AreEqual(new OverviewBand(50.0, 40.0), band);
	}

	[TestMethod]
	public void GetViewportBand_OverALongDocument_KeepsItsMinimumHeightInsideTheRuler()
	{
		OverviewBand band = OverviewRulerOperations.GetViewportBand(
			scrollOffset: 1_999_900.0,
			viewportHeight: 400.0,
			documentHeight: 2_000_000.0,
			rulerHeight: 200.0,
			minBandHeight: 4.0
		);

		Assert.AreEqual(4.0, band.Height);
		Assert.IsLessThanOrEqualTo(200.0, band.Bottom);
	}

	[TestMethod]
	public void GetViewportBand_OfADocumentThatFitsTheViewport_IsTheWholeRuler()
	{
		Assert.AreEqual(
			new OverviewBand(0.0, 200.0),

			OverviewRulerOperations.GetViewportBand(
				scrollOffset: 0.0,
				viewportHeight: 400.0,
				documentHeight: 300.0,
				rulerHeight: 200.0,
				minBandHeight: 4.0
			)
		);
	}

	[TestMethod]
	public void GetScrollOffset_CentersTheViewportOnTheClickedPoint()
	{
		// A click at half the ruler is half the document, and the viewport of 400 centers there.
		Assert.AreEqual(
			800.0,
			OverviewRulerOperations.GetScrollOffset(rulerY: 100.0, viewportHeight: 400.0, documentHeight: 2000.0, rulerHeight: 200.0)
		);
	}

	[TestMethod]
	public void GetScrollOffset_NearTheEnds_StaysInsideTheDocument()
	{
		Assert.AreEqual(0.0, OverviewRulerOperations.GetScrollOffset(rulerY: 5.0, viewportHeight: 400.0, documentHeight: 2000.0, rulerHeight: 200.0));

		Assert.AreEqual(
			1600.0,
			OverviewRulerOperations.GetScrollOffset(rulerY: 199.0, viewportHeight: 400.0, documentHeight: 2000.0, rulerHeight: 200.0)
		);

		Assert.AreEqual(
			1600.0,
			OverviewRulerOperations.GetScrollOffset(rulerY: 500.0, viewportHeight: 400.0, documentHeight: 2000.0, rulerHeight: 200.0)
		);
	}

	[TestMethod]
	public void GetScrollOffset_OfADocumentThatFitsTheViewport_IsZero()
	{
		Assert.AreEqual(
			0.0,
			OverviewRulerOperations.GetScrollOffset(rulerY: 100.0, viewportHeight: 400.0, documentHeight: 300.0, rulerHeight: 200.0)
		);
	}

	[TestMethod]
	public void GetMinimapFirstLineIndex_FollowsTheScrollProportionally()
	{
		Assert.AreEqual(0, OverviewRulerOperations.GetMinimapFirstLineIndex(0.0, 1000, 100));
		Assert.AreEqual(450, OverviewRulerOperations.GetMinimapFirstLineIndex(0.5, 1000, 100));
		Assert.AreEqual(900, OverviewRulerOperations.GetMinimapFirstLineIndex(1.0, 1000, 100));
		Assert.AreEqual(0, OverviewRulerOperations.GetMinimapFirstLineIndex(0.7, 50, 100));
	}
}
