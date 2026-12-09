using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Editor.LineStatus;
using Nickelony.CodeKit.Editor.Overview;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
#if AVALONIA
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Overview;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Overview;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the overview ruler over a hosted editor: where its marks sit with a fold in the text, and what a click
/// or a drag scrolls to.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class OverviewRulerTests
{
	private const double RulerHeight = 400.0;

	private static string Lines(int count) => string.Join("\r\n", Enumerable.Range(1, count).Select(line => $"line {line}"));

	private static double ViewportHeightOf(TextEditor editor) =>
#if AVALONIA
		editor.TextArea.TextView.Bounds.Height;
#else
		editor.TextArea.TextView.ActualHeight;
#endif

	private static void Settle(TextEditor editor, HostWindow hostWindow)
	{
		editor.UpdateLayout();
		editor.TextArea.TextView.EnsureVisualLines();
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);
	}

	private static TextRange LineRange(TextEditor editor, int lineNumber) => new(editor.Document.GetLineByNumber(lineNumber).Offset, 1);

	[TestMethod]
	public void BuildFrame_MarksADiagnosticInAFoldedRegionAtTheTopOfTheFoldAndCountsTheFoldedHeightOut()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(40));
		using HostWindow _ = hostWindow;

		var manager = FoldingManager.Install(editor.TextArea);

		// Lines 12 to 30 are folded into line 11.
		int foldStart = editor.Document.GetLineByNumber(11).EndOffset;
		int foldEnd = editor.Document.GetLineByNumber(30).EndOffset;

		manager.UpdateFoldings([new NewFolding(foldStart, foldEnd) { DefaultClosed = true }], firstErrorOffset: -1);
		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor);

		ruler.SetDiagnostics([
			new DiagnosticSpan(LineRange(editor, 20), DiagnosticSeverity.Error),
			new DiagnosticSpan(LineRange(editor, 35), DiagnosticSeverity.Error),
		]);

		TextView textView = editor.TextArea.TextView;
		double documentHeight = textView.DocumentHeight;

		var marks = ruler.BuildFrame(RulerHeight).Marks.Where(mark => mark.Lane == 2).ToList();

		Assert.AreEqual(textView.GetVisualTopByDocumentLine(12), textView.GetVisualTopByDocumentLine(20), "A folded line has the top of its fold.");
		Assert.IsLessThan(40 * textView.DefaultLineHeight, documentHeight, "The folded lines take no height.");
		Assert.HasCount(2, marks);
		Assert.AreEqual(textView.GetVisualTopByDocumentLine(20) / documentHeight * RulerHeight, marks[0].Band.Top, 0.001);
		Assert.AreEqual(textView.GetVisualTopByDocumentLine(35) / documentHeight * RulerHeight, marks[1].Band.Top, 0.001);
		Assert.IsLessThan(marks[1].Band.Top, marks[0].Band.Top);
	}

	[TestMethod]
	public void BuildFrame_PutsEachSourceInItsLane()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(100));
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor);
		var controller = new FindController { Text = editor.Text, Query = new FindQuery("line 5") };

		ruler.AddTrack(new StubLineStatusSource(() => editor.Document, [10, 60], notifiesChanges: false), Brushes.Green);
		ruler.FindController = controller;
		ruler.SetDiagnostics([new DiagnosticSpan(LineRange(editor, 80), DiagnosticSeverity.Warning)]);
		editor.TextArea.Caret.Line = 3;

		IReadOnlyList<int> lanes = [.. ruler.BuildFrame(RulerHeight).Marks.Select(mark => mark.Lane)];

		Assert.AreEqual(2, lanes.Count(lane => lane == 0), "The track marks two lines in the left lane.");
		Assert.IsGreaterThanOrEqualTo(1, lanes.Count(lane => lane == 1), "The find matches mark the middle lane.");
		Assert.AreEqual(1, lanes.Count(lane => lane == 2), "The warning marks the right lane.");
		Assert.AreEqual(1, lanes.Count(lane => lane == 3), "The caret line has a mark of its own.");
	}

	[TestMethod]
	public void BuildFrame_ASourceThatNotifiesItsChanges_IsReadAgainOnlyAfterItChangedOrTheTextDid()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(100));
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor);
		var source = new StubLineStatusSource(() => editor.Document, [10, 60]);

		ruler.AddTrack(source, Brushes.Green);

		IReadOnlyList<OverviewBand> first = [.. ruler.BuildFrame(RulerHeight).Marks.Where(mark => mark.Lane == 0).Select(mark => mark.Band)];

		editor.TextArea.Caret.Line = 5;
		editor.TextArea.Caret.Line = 6;

		IReadOnlyList<OverviewBand> second = [.. ruler.BuildFrame(RulerHeight).Marks.Where(mark => mark.Lane == 0).Select(mark => mark.Band)];

		Assert.AreEqual(1, source.ReadCalls, "A caret move and a second frame do not read the source again.");
		Assert.AreEqual(2, first.Count);
		Assert.AreSequenceEqual(first, second);

		source.RaiseChanged();
		ruler.BuildFrame(RulerHeight);

		Assert.AreEqual(2, source.ReadCalls, "A change of the source reads it again.");

		editor.Document.Insert(0, "added\r\n");
		ruler.BuildFrame(RulerHeight);

		Assert.AreEqual(3, source.ReadCalls, "An edit of the text reads it again.");
	}

	[TestMethod]
	public void ClearTracks_StopsListeningToTheSourcesItRemoved_AndAnAddedTrackListensOnce()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(100));
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor);
		var source = new StubLineStatusSource(() => editor.Document, [10, 60]);

		ruler.AddTrack(source, Brushes.Green);
		ruler.AddTrack(source, Brushes.Red);

		Assert.AreEqual(1, source.ChangedSubscriberCount, "Two tracks of one source share one subscription.");

		ruler.ClearTracks();

		Assert.AreEqual(0, source.ChangedSubscriberCount, "A removed source no longer reaches the ruler.");

		ruler.AddTrack(source, Brushes.Green);

		Assert.AreEqual(1, source.ChangedSubscriberCount, "A track that is added again listens again.");
	}

	[TestMethod]
	public void BuildFrame_ASourceThatDoesNotNotify_IsReadOnEveryFrame()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(100));
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor);
		var source = new PlainLineStatusSource([10]);

		ruler.AddTrack(source, Brushes.Green);

		ruler.BuildFrame(RulerHeight);
		ruler.BuildFrame(RulerHeight);

		Assert.AreEqual(2, source.ReadCalls);
	}

	[TestMethod]
	public void LostCapture_EndsAMinimapDragSoTheWindowFollowsTheScrollAgain()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(500));
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };

		ruler.BuildFrame(RulerHeight);
		ruler.ScrollToPoint(x: 10.0, y: 50.0, height: RulerHeight, isStart: true);

		Assert.IsTrue(ruler.IsDragging);

		RaiseCaptureLost(ruler);

		Assert.IsFalse(ruler.IsDragging);
	}

	[TestMethod]
	public void BuildFrame_PutsTheViewportBandWhereTheScrollIs()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(500));
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		TextView textView = editor.TextArea.TextView;
		var ruler = new OverviewRuler(editor);
		OverviewBand atTop = ruler.BuildFrame(RulerHeight).Viewport;

		ScrollOffsetTo(editor, textView.DocumentHeight / 2.0);
		Settle(editor, hostWindow);

		OverviewBand atMiddle = ruler.BuildFrame(RulerHeight).Viewport;

		Assert.AreEqual(0.0, atTop.Top, 0.5);
		Assert.IsGreaterThan(RulerHeight / 3.0, atMiddle.Top);
		Assert.AreEqual(atTop.Height, atMiddle.Height, 0.5);
	}

	[TestMethod]
	public void ScrollToPoint_OnTheStrip_CentersTheViewportOnThePointOfTheDocument()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(500));
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		TextView textView = editor.TextArea.TextView;
		var ruler = new OverviewRuler(editor);

		double expected = OverviewRulerOperations.GetScrollOffset(
			rulerY: RulerHeight / 2.0,
			viewportHeight: ViewportHeightOf(editor),
			documentHeight: textView.DocumentHeight,
			RulerHeight
		);

		ruler.ScrollToPoint(x: 5.0, y: RulerHeight / 2.0, height: RulerHeight, isStart: true);
		ruler.EndDrag();
		Settle(editor, hostWindow);

		Assert.IsGreaterThan(0.0, expected);
		Assert.AreEqual(expected, textView.ScrollOffset.Y, 1.0);
	}

	[TestMethod]
	public void ScrollToPoint_OnTheMinimap_CentersTheViewportOnTheLineUnderThePoint()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(500));
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		TextView textView = editor.TextArea.TextView;
		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };
		int lineHeight = MinimapOptions.Default.LineHeight;

		// The window is built first, because the point maps through the first line it shows.
		ruler.BuildFrame(RulerHeight);

		double expected = Math.Clamp(
			textView.GetVisualTopByDocumentLine(51) - (ViewportHeightOf(editor) / 2.0),
			0.0,
			textView.DocumentHeight - ViewportHeightOf(editor)
		);

		ruler.ScrollToPoint(x: 10.0, y: 50 * lineHeight, height: RulerHeight, isStart: true);
		ruler.EndDrag();
		Settle(editor, hostWindow);

		Assert.IsGreaterThan(0.0, expected);
		Assert.AreEqual(expected, textView.ScrollOffset.Y, 1.0);
	}

	[TestMethod]
	public void ScrollToPoint_DraggingTheMinimapSliderToTheBottom_ReachesTheEndOfALongDocument() => AssertSliderDragReachesTheEnd(new MinimapOptions());

	[TestMethod]
	public void ScrollToPoint_DraggingTheMinimapSliderThatRendersCharacters_ReachesTheEndOfALongDocument() =>
		AssertSliderDragReachesTheEnd(new MinimapOptions { RenderCharacters = true });

	[TestMethod]
	public void ScrollToPoint_PressingOutsideTheSliderOfAProportionalMinimap_ScrollsToTheLineAndStartsNoDrag()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(5000), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		TextView textView = editor.TextArea.TextView;
		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };
		OverviewBand slider = ruler.BuildFrame(RulerHeight).MinimapSlider;
		double pressY = 200.0;

		Assert.IsGreaterThan(slider.Bottom, pressY, "The press is below the slider.");

		// The window is at the top, so the row at 200 shows the line 101.
		double expected = Math.Clamp(
			textView.GetVisualTopByDocumentLine(101) - (ViewportHeightOf(editor) / 2.0),
			0.0,
			textView.DocumentHeight - ViewportHeightOf(editor)
		);

		ruler.ScrollToPoint(x: 4.0, y: pressY, height: RulerHeight, isStart: true);
		Settle(editor, hostWindow);

		Assert.AreEqual(expected, textView.ScrollOffset.Y, 1.0, "A press outside the slider reveals the line under the pointer.");
		Assert.IsFalse(ruler.IsDragging, "It starts no drag, because the window moved and the slider is not under the pointer.");

		double revealed = textView.ScrollOffset.Y;

		ruler.BuildFrame(RulerHeight);
		ruler.ScrollToPoint(x: 4.0, y: 350.0, height: RulerHeight, isStart: false);
		ruler.ScrollToPoint(x: 300.0, y: RulerHeight, height: RulerHeight, isStart: false);
		ruler.EndDrag();
		Settle(editor, hostWindow);

		Assert.AreEqual(revealed, textView.ScrollOffset.Y, 1.0, "The moves that follow the press scroll nothing.");
	}

	[TestMethod]
	public void ScrollToPoint_PressingOutsideTheSliderUnderFill_StartsADragFromTheCenterOfTheSlider()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(5000), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		TextView textView = editor.TextArea.TextView;
		var ruler = new OverviewRuler(editor) { IsMinimapShown = true, MinimapOptions = new MinimapOptions { Size = MinimapSizeMode.Fill } };
		OverviewBand slider = ruler.BuildFrame(RulerHeight).MinimapSlider;
		double scrollRange = textView.DocumentHeight - ViewportHeightOf(editor);
		double travel = RulerHeight - slider.Height;
		double pressY = 100.0;

		Assert.IsGreaterThan(slider.Bottom, pressY, "The press is below the slider.");

		ruler.ScrollToPoint(x: 4.0, y: pressY, height: RulerHeight, isStart: true);
		Settle(editor, hostWindow);

		Assert.IsTrue(ruler.IsDragging, "A press outside the slider of a minimap that shows the whole document starts a drag.");
		Assert.AreEqual((pressY - (slider.Height / 2.0)) / travel * scrollRange, textView.ScrollOffset.Y, scrollRange * 0.01, "The slider is centered on the pointer.");

		ruler.ScrollToPoint(x: 4.0, y: pressY + 40.0, height: RulerHeight, isStart: false);
		Settle(editor, hostWindow);

		Assert.AreEqual((pressY + 40.0 - (slider.Height / 2.0)) / travel * scrollRange, textView.ScrollOffset.Y, scrollRange * 0.01, "A move of 40 units is 40 units of travel.");

		ruler.ScrollToPoint(x: 4.0, y: RulerHeight, height: RulerHeight, isStart: false);
		ruler.EndDrag();
		Settle(editor, hostWindow);

		Assert.AreEqual(scrollRange, textView.ScrollOffset.Y, 1.0, "The bottom of the ruler is the end of the document.");
	}

	[TestMethod]
	public void ScrollToPoint_DraggingAboveTheTopOfTheRuler_ScrollsToTheStartOfTheDocument()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(5000), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		TextView textView = editor.TextArea.TextView;
		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };
		OverviewBand slider = ruler.BuildFrame(RulerHeight).MinimapSlider;

		ruler.ScrollToPoint(x: 4.0, y: slider.Top + 1.0, height: RulerHeight, isStart: true);
		ruler.ScrollToPoint(x: 4.0, y: 200.0, height: RulerHeight, isStart: false);
		Settle(editor, hostWindow);

		Assert.IsGreaterThan(0.0, textView.ScrollOffset.Y);

		ruler.BuildFrame(RulerHeight);
		ruler.ScrollToPoint(x: 4.0, y: -50.0, height: RulerHeight, isStart: false);
		ruler.EndDrag();
		Settle(editor, hostWindow);

		Assert.AreEqual(0.0, textView.ScrollOffset.Y, 1.0, "A pointer above the ruler is the top of the slider's travel.");
	}

	[TestMethod]
	public void ScrollToPoint_OnADocumentThatDoesNotScroll_StartsAndEndsADragWithoutScrolling()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(10), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };
		OverviewBand slider = ruler.BuildFrame(RulerHeight).MinimapSlider;

		Assert.AreEqual(ruler.BuildFrame(RulerHeight).MinimapSlider.Height, slider.Height);

		ruler.ScrollToPoint(x: 4.0, y: slider.Top + 1.0, height: RulerHeight, isStart: true);

		Assert.IsTrue(ruler.IsDragging, "A press on the minimap starts a drag even when the document fits.");

		ruler.ScrollToPoint(x: 4.0, y: 300.0, height: RulerHeight, isStart: false);
		ruler.EndDrag();
		Settle(editor, hostWindow);

		Assert.AreEqual(0.0, editor.TextArea.TextView.ScrollOffset.Y);
		Assert.IsFalse(ruler.IsDragging);
	}

	[TestMethod]
	public void ScrollToPoint_DraggingTheMinimapSliderAtScaleThree_ReachesTheEndOfALongDocument() =>
		AssertSliderDragReachesTheEnd(new MinimapOptions { Scale = 3 });

	[TestMethod]
	public void ScrollToPoint_DraggingTheMinimapSliderUnderFill_ReachesTheEndOfALongDocument() =>
		AssertSliderDragReachesTheEnd(new MinimapOptions { Size = MinimapSizeMode.Fill });

	[TestMethod]
	public void ScrollToPoint_DraggingTheMinimapSliderUnderFit_ReachesTheEndOfALongDocument() =>
		AssertSliderDragReachesTheEnd(new MinimapOptions { Size = MinimapSizeMode.Fit });

	[TestMethod]
	public void ScrollToPoint_ClickingTheMinimapUnderFill_ScrollsToTheLineThatTheRowStandsFor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(5000), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		TextView textView = editor.TextArea.TextView;
		var ruler = new OverviewRuler(editor) { IsMinimapShown = true, MinimapOptions = new MinimapOptions { Size = MinimapSizeMode.Fill } };

		ruler.BuildFrame(RulerHeight);

		// The 5,000 lines fit 200 rows of two pixels, so a row stands for 25 lines and half of the ruler is the line 2,500.
		double expected = Math.Clamp(
			textView.GetVisualTopByDocumentLine(2501) - (ViewportHeightOf(editor) / 2.0),
			0.0,
			textView.DocumentHeight - ViewportHeightOf(editor)
		);

		ruler.ScrollToPoint(x: 10.0, y: RulerHeight / 2.0, height: RulerHeight, isStart: true);
		ruler.EndDrag();
		Settle(editor, hostWindow);

		Assert.AreEqual(expected, textView.ScrollOffset.Y, textView.DefaultLineHeight * 26.0);
	}

	[TestMethod]
	public void BuildFrame_UnderFillOrFit_FitsALongDocumentIntoTheHeightOfTheMinimap()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(5000), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };
		OverviewBand proportional = ruler.BuildFrame(RulerHeight).MinimapSlider;

		ScrollOffsetTo(editor, editor.TextArea.TextView.DocumentHeight);
		Settle(editor, hostWindow);

		foreach (MinimapSizeMode size in new[] { MinimapSizeMode.Fill, MinimapSizeMode.Fit })
		{
			ruler.MinimapOptions = new MinimapOptions { Size = size };

			OverviewBand slider = ruler.BuildFrame(RulerHeight).MinimapSlider;

			Assert.IsGreaterThan(slider.Height * 5.0, proportional.Height, $"{size}: a row stands for 25 lines, so the slider is far smaller.");
			Assert.AreEqual(RulerHeight, slider.Bottom, 2.0, $"{size}: at the end of the document the slider is at the bottom of the whole minimap.");
		}
	}

	[TestMethod]
	public void BuildFrame_WithTheSliderOnMouseOver_ShowsItOnlyWhileThePointerIsOverTheMinimapOrADragRuns()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(500), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };

		Assert.IsTrue(ruler.BuildFrame(RulerHeight).ShowsMinimapSlider, "The default shows the slider.");

		ruler.MinimapOptions = new MinimapOptions { SliderVisibility = MinimapSliderVisibilityMode.MouseOver };

		Assert.IsFalse(ruler.BuildFrame(RulerHeight).ShowsMinimapSlider);

		ruler.UpdateMinimapHover(x: 200.0, y: 50.0, height: RulerHeight);

		Assert.IsFalse(ruler.BuildFrame(RulerHeight).ShowsMinimapSlider, "A pointer outside the minimap does not show the slider.");

		ruler.UpdateMinimapHover(x: 10.0, y: 50.0, height: RulerHeight);

		Assert.IsTrue(ruler.BuildFrame(RulerHeight).ShowsMinimapSlider);

		// A pointer that left through the top or the bottom of the ruler, as a captured drag does, is not over the minimap.
		ruler.UpdateMinimapHover(x: 10.0, y: -1.0, height: RulerHeight);

		Assert.IsFalse(ruler.BuildFrame(RulerHeight).ShowsMinimapSlider);

		ruler.UpdateMinimapHover(x: 10.0, y: RulerHeight, height: RulerHeight);

		Assert.IsFalse(ruler.BuildFrame(RulerHeight).ShowsMinimapSlider);

		ruler.UpdateMinimapHover(x: 10.0, y: 50.0, height: RulerHeight);
		ruler.ClearMinimapHover();

		Assert.IsFalse(ruler.BuildFrame(RulerHeight).ShowsMinimapSlider);

		ruler.ScrollToPoint(x: 10.0, y: 50.0, height: RulerHeight, isStart: true);

		Assert.IsTrue(ruler.BuildFrame(RulerHeight).ShowsMinimapSlider, "A drag keeps the slider whatever the pointer does.");

		ruler.EndDrag();

		Assert.IsFalse(ruler.BuildFrame(RulerHeight).ShowsMinimapSlider);
	}

	[TestMethod]
	public void BuildFrame_UnderFill_SpacesOutAShortDocumentAndFitKeepsItsSize()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(10), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };
		double Height(MinimapSizeMode size)
		{
			ruler.MinimapOptions = new MinimapOptions { Size = size };

			return ruler.BuildFrame(RulerHeight).MinimapSlider.Height;
		}

		double proportional = Height(MinimapSizeMode.Proportional);

		Assert.AreEqual(proportional, Height(MinimapSizeMode.Fit), 0.01, "Fit never makes a short document larger.");
		Assert.AreEqual(proportional * 4.0, Height(MinimapSizeMode.Fill), 0.01, "Fill spaces out by at most four.");
	}

	// A press on the slider, a move to the middle of its travel, a render, and a move to the bottom of the ruler.
	private static void AssertSliderDragReachesTheEnd(MinimapOptions options)
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(5000), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		TextView textView = editor.TextArea.TextView;
		var ruler = new OverviewRuler(editor) { IsMinimapShown = true, MinimapOptions = options };
		OverviewRuler.RulerFrame frame = ruler.BuildFrame(RulerHeight);
		double scrollRange = textView.DocumentHeight - ViewportHeightOf(editor);
		double travel = (RulerHeight - (RulerHeight % options.LinePitch)) - frame.MinimapSlider.Height;
		double x = 4.0;

		Assert.IsLessThan(RulerHeight * 0.75, frame.MinimapSlider.Height, "The slider is a part of the minimap window, so it has room to travel.");

		// The press lands on the slider, one unit below its top.
		double pressY = frame.MinimapSlider.Top + 1.0;

		ruler.ScrollToPoint(x, y: pressY, height: RulerHeight, isStart: true);
		ruler.ScrollToPoint(x, y: pressY + (travel / 2.0), height: RulerHeight, isStart: false);
		Settle(editor, hostWindow);

		Assert.AreEqual(scrollRange / 2.0, textView.ScrollOffset.Y, scrollRange * 0.01, "Half the slider travel is half the document.");

		// The render after the first move shifts the minimap window, and the drag goes on from the new frame.
		ruler.BuildFrame(RulerHeight);
		ruler.ScrollToPoint(x, y: RulerHeight, height: RulerHeight, isStart: false);
		ruler.EndDrag();
		Settle(editor, hostWindow);

		Assert.AreEqual(scrollRange, textView.ScrollOffset.Y, 1.0, "The bottom of the minimap is the end of the document.");
	}

	[TestMethod]
	public void IsMinimapShown_IsOffByDefaultAndWidensTheRulerWhenSet()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(10));
		using HostWindow _ = hostWindow;

		var ruler = new OverviewRuler(editor);

		Assert.IsFalse(ruler.IsMinimapShown);
		Assert.IsFalse(ruler.BuildFrame(RulerHeight).ShowsMinimap);

		ruler.IsMinimapShown = true;

		Assert.IsTrue(ruler.BuildFrame(RulerHeight).ShowsMinimap);
		Assert.AreEqual(MinimapOptions.Default.MaxColumns, ruler.BuildFrame(RulerHeight).StripLeft);
	}

	[TestMethod]
	public void MinimapOptions_WithRenderCharacters_KeepsTheWidthOfTheMinimap()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(10), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };

		Assert.AreEqual(MinimapOptions.Default.MaxColumns, ruler.BuildFrame(RulerHeight).StripLeft);

		ruler.MinimapOptions = new MinimapOptions { RenderCharacters = true };

		OverviewRuler.RulerFrame frame = ruler.BuildFrame(RulerHeight);

		Assert.AreEqual(MinimapOptions.Default.MaxColumns, frame.StripLeft, "Characters make the minimap no wider.");
		Assert.AreEqual(frame.StripLeft, frame.MinimapWidth);
	}

	[TestMethod]
	public void MinimapOptions_WithAFractionalScale_MakesTheMinimapThatManyColumnsWideWhateverRenderCharactersSays()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(10), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };

		foreach (double scale in new[] { 0.5, 0.75, 1.25, 2.25, 3.0 })
		{
			foreach (bool characters in new[] { false, true })
			{
				ruler.MinimapOptions = new MinimapOptions { Scale = scale, RenderCharacters = characters };

				OverviewRuler.RulerFrame frame = ruler.BuildFrame(RulerHeight);

				Assert.AreEqual(MinimapOptions.Default.MaxColumns * scale, frame.MinimapWidth, $"Scale {scale}, characters {characters}.");
				Assert.AreEqual(frame.MinimapWidth, frame.StripLeft);
			}
		}
	}

	[TestMethod]
	public void ScrollToPoint_OnAFractionalMinimap_CentersTheViewportOnTheLineAtThePositionOfThatLine()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(500), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		TextView textView = editor.TextArea.TextView;
		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };

		foreach (bool characters in new[] { false, true })
		{
			foreach (double scale in new[] { 0.5, 1.25, 3.0 })
			{
				var options = new MinimapOptions { Scale = scale, RenderCharacters = characters };

				ruler.MinimapOptions = options;

				ScrollOffsetTo(editor, 0.0);
				Settle(editor, hostWindow);

				OverviewBand slider = ruler.BuildFrame(RulerHeight).MinimapSlider;

				// A press below the slider reveals the line under it, and the window is at the top, so the row of a line index is that line.
				int firstBelow = (int)(slider.Bottom / options.LinePitch) + 2;
				int windowLines = (int)(RulerHeight / options.LinePitch);

				double deviceScale = ruler.Surface.DeviceScale;

				foreach (int lineIndex in new[] { firstBelow, (firstBelow + windowLines) / 2, windowLines - 2 })
				{
					double expected = Math.Clamp(
						textView.GetVisualTopByDocumentLine(lineIndex + 1) - (ViewportHeightOf(editor) / 2.0),
						0.0,
						textView.DocumentHeight - ViewportHeightOf(editor)
					);

					// The line is where the options put it and where its first pixel row is, which a fractional pitch rounds down to a device pixel.
					double ideal = lineIndex * options.LinePitch;
					double painted = Math.Floor((ideal * deviceScale) + 1e-6) / deviceScale;

					foreach (double y in new[] { ideal, painted })
					{
						ScrollOffsetTo(editor, 0.0);
						Settle(editor, hostWindow);
						ruler.BuildFrame(RulerHeight);

						ruler.ScrollToPoint(x: 10.0, y, height: RulerHeight, isStart: true);
						ruler.EndDrag();
						Settle(editor, hostWindow);

						Assert.AreEqual(expected, textView.ScrollOffset.Y, 1.0, $"Scale {scale}, characters {characters}, line {lineIndex}, at {y}.");
					}
				}
			}
		}
	}

	[TestMethod]
	public void MinimapOptions_WithAScale_MakesTheMinimapThatManyTimesWiderAndItsSliderTaller()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(500), static editor => editor.Width = 1600.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };
		OverviewRuler.RulerFrame one = ruler.BuildFrame(RulerHeight);

		ruler.MinimapOptions = new MinimapOptions { Scale = 2 };

		OverviewRuler.RulerFrame two = ruler.BuildFrame(RulerHeight);

		Assert.AreEqual(one.MinimapWidth * 2.0, two.MinimapWidth);
		Assert.AreEqual(one.MinimapSlider.Height * 2.0, two.MinimapSlider.Height, 2.0, "A line is twice as tall, so the slider that covers the same lines is too.");
	}

	[TestMethod]
	public void GetMinimapWidth_KeepsTheFullWidthInAWideHostAndBeforeTheFirstLayout()
	{
		Assert.AreEqual(120, OverviewRuler.GetMinimapWidth(hostWidth: 0.0, maxWidth: 120));
		Assert.AreEqual(120, OverviewRuler.GetMinimapWidth(hostWidth: double.NaN, maxWidth: 120));
		Assert.AreEqual(120, OverviewRuler.GetMinimapWidth(hostWidth: 800.0, maxWidth: 120));
	}

	[TestMethod]
	public void GetMinimapWidth_InANarrowHostTakesAQuarterOfItLessTheStrip()
	{
		// A quarter of 240 is 60, and the 14 pixel strip takes its part of it.
		Assert.AreEqual(46, OverviewRuler.GetMinimapWidth(hostWidth: 240.0, maxWidth: 120));
	}

	[TestMethod]
	public void GetMinimapWidth_WhenTheHostLeavesTooFewPixels_HidesTheMinimap()
	{
		Assert.AreEqual(0, OverviewRuler.GetMinimapWidth(hostWidth: 100.0, maxWidth: 120));
		Assert.AreEqual(10, OverviewRuler.GetMinimapWidth(hostWidth: 100.0, maxWidth: 10));
	}

	[TestMethod]
	public void GetMinimapWidth_WithAlwaysVisibility_KeepsTheFewestPixelsInAHostThatHidesTheMinimapOtherwise()
	{
		Assert.AreEqual(0, OverviewRuler.GetMinimapWidth(hostWidth: 100.0, maxWidth: 120));
		Assert.AreEqual(24, OverviewRuler.GetMinimapWidth(hostWidth: 100.0, maxWidth: 120, MinimapVisibilityMode.Always));
		Assert.AreEqual(10, OverviewRuler.GetMinimapWidth(hostWidth: 100.0, maxWidth: 10, MinimapVisibilityMode.Always));
		Assert.AreEqual(46, OverviewRuler.GetMinimapWidth(hostWidth: 240.0, maxWidth: 120, MinimapVisibilityMode.Always), "A host with room is not changed.");
		Assert.AreEqual(6, OverviewRuler.GetMinimapWidth(hostWidth: 20.0, maxWidth: 120, MinimapVisibilityMode.Always), "The minimap never takes the whole host.");
	}

	[TestMethod]
	public void BuildFrame_InAVeryNarrowEditor_WithAlwaysVisibility_ShowsTheMinimap()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(10), static editor => editor.Width = 90.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };

		Assert.AreEqual(MinimapVisibilityMode.Automatic, MinimapOptions.Default.Visibility);
		Assert.IsFalse(ruler.BuildFrame(RulerHeight).ShowsMinimap, "The default hides the minimap in a narrow editor.");

		ruler.MinimapOptions = new MinimapOptions { Visibility = MinimapVisibilityMode.Always };

		OverviewRuler.RulerFrame frame = ruler.BuildFrame(RulerHeight);

		Assert.IsTrue(frame.ShowsMinimap);
		Assert.IsGreaterThan(0.0, frame.StripLeft);
		Assert.IsLessThan(90.0, frame.StripLeft + 14.0);
	}

	[TestMethod]
	public void BuildFrame_InANarrowEditor_ShrinksTheMinimapSoItNeverCoversMostOfTheText()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(10), static editor => editor.Width = 240.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };
		var frame = ruler.BuildFrame(RulerHeight);

		Assert.IsTrue(frame.ShowsMinimap);
		Assert.IsLessThan(MinimapOptions.Default.MaxColumns, frame.StripLeft);
		Assert.IsLessThanOrEqualTo(240.0 / 4.0, frame.StripLeft + 14.0);
		Assert.AreEqual(frame.StripLeft, frame.MinimapWidth);
	}

	[TestMethod]
	public void BuildFrame_InAVeryNarrowEditor_HidesTheMinimap()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(10), static editor => editor.Width = 90.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };
		var frame = ruler.BuildFrame(RulerHeight);

		Assert.IsFalse(frame.ShowsMinimap);
		Assert.AreEqual(0.0, frame.StripLeft);
	}

	[TestMethod]
	public void BuildFrame_AfterTheEditorIsNarrowed_FollowsTheNewWidth()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(Lines(10), static editor => editor.Width = 800.0);
		using HostWindow _ = hostWindow;

		Settle(editor, hostWindow);

		var ruler = new OverviewRuler(editor) { IsMinimapShown = true };

		Assert.AreEqual(MinimapOptions.Default.MaxColumns, ruler.BuildFrame(RulerHeight).StripLeft);

		editor.Width = 240.0;
		Settle(editor, hostWindow);

		Assert.IsLessThan(MinimapOptions.Default.MaxColumns, ruler.BuildFrame(RulerHeight).StripLeft);
	}

	private static void RaiseCaptureLost(OverviewRuler ruler) =>
#if AVALONIA
		ruler.RaiseEvent(new PointerCaptureLostEventArgs(ruler, new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true)));
#else
		ruler.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, timestamp: 0) { RoutedEvent = Mouse.LostMouseCaptureEvent });
#endif

	private static void ScrollOffsetTo(TextEditor editor, double verticalOffset) =>
#if AVALONIA
		((IScrollable)editor.TextArea.TextView).Offset = new Vector(0.0, verticalOffset);
#else
		editor.ScrollToVerticalOffset(verticalOffset);
#endif

	/// <summary>A source that raises no change notification, so the ruler cannot know when its lines moved.</summary>
	private sealed class PlainLineStatusSource(IReadOnlyList<int> lineNumbers) : ILineStatusSource
	{
		public int ReadCalls { get; private set; }

		public IReadOnlyList<int> GetMarkedLineNumbers()
		{
			ReadCalls++;
			return lineNumbers;
		}
	}
}
