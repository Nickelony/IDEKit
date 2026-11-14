using System.Diagnostics;
using System.IO;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
#endif

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Measures the frames of an editor that scrolls forty lines at a time, with and without the modern look, in a window of the sample.</summary>
/// <remarks>
/// A frame sets the scroll position and lays the visible lines out. The budget is wide, because it only has to catch a look that makes a frame
/// cost a multiple, and a run under heavy load can break it; rerun a failing test alone before reading it as a regression.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.Performance)]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class SampleEditorLookPerformanceTests
{
	private const int ScrolledLines = 40;
	private const int FramesPerSample = 30;
	private const int Samples = 5;

	private const double FrameBudgetMilliseconds = 50.0;

	[TestMethod]
	public async Task AFortyLineScrollFrame_StaysWithinItsBudget_WithAndWithoutTheModernLook()
	{
		using var directory = new TemporaryDirectory("sample-");
		string path = Path.Combine(directory.Path, "long.lua");

		File.WriteAllLines(path, Enumerable.Range(0, 20_000).Select(index => $"local value_{index} = compute(\"item {index}\", {index} * 2) -- the line {index}"));

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SamplePane pane = await window.Workbench.Tabs.OpenAsync(path);

				double classic = MillisecondsPerFrame(window, pane, modern: false);
				double modern = MillisecondsPerFrame(window, pane, modern: true);

				Console.WriteLine($"scroll frame of {ScrolledLines} lines: classic {classic:F3} ms, modern {modern:F3} ms");

				Assert.IsLessThan(FrameBudgetMilliseconds, classic, $"A classic scroll frame took {classic:F3} ms.");
				Assert.IsLessThan(FrameBudgetMilliseconds, modern, $"A modern scroll frame took {modern:F3} ms.");
			}
		);
	}

	private static double MillisecondsPerFrame(SampleWindow window, SamplePane pane, bool modern)
	{
		pane.Session.Look.IsModern = modern;
		Flush(window);

		double step = ScrolledLines * pane.Editor.TextArea.TextView.DefaultLineHeight;
		double start = 1000 * pane.Editor.TextArea.TextView.DefaultLineHeight;

		var best = TimeSpan.MaxValue;

		// The first sample realizes the lines and warms the code up, so only the fastest sample counts.
		for (int sample = 0; sample <= Samples; sample++)
		{
			var stopwatch = Stopwatch.StartNew();

			for (int frame = 0; frame < FramesPerSample; frame++)
			{
				ScrollTo(pane, start + ((frame % 2) * step));
				Flush(window);
			}

			stopwatch.Stop();

			if (sample > 0 && stopwatch.Elapsed < best)
				best = stopwatch.Elapsed;
		}

		return best.TotalMilliseconds / FramesPerSample;
	}

#if AVALONIAEDIT
	private static void ScrollTo(SamplePane pane, double offset)
	{
		// The editor's own ScrollToVerticalOffset does nothing in this engine, so the scroll viewer of its template moves.
		ScrollViewer scrollViewer = pane.Editor.GetVisualDescendants().OfType<ScrollViewer>().First();
		scrollViewer.Offset = new Vector(scrollViewer.Offset.X, offset);
	}

	private static void Flush(SampleWindow window)
	{
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();
		AvaloniaHeadlessPlatform.ForceRenderTimerTick();
	}
#else
	private static void ScrollTo(SamplePane pane, double offset) => pane.Editor.ScrollToVerticalOffset(offset);

	private static void Flush(SampleWindow window) => window.UpdateLayout();
#endif // AVALONIAEDIT
}
