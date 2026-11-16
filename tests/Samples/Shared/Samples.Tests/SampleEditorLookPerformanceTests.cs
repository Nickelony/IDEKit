using System.Diagnostics;
using System.IO;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
#endif

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Measures the frames of an editor that scrolls forty lines at a time, with and without the modern look, in a window
/// of the sample.
/// </summary>
/// <remarks>
/// <para>
/// A frame sets the scroll position and lays the visible lines out. The test judges
/// the modern look against the classic look, which it measures in the same run, one sample of each in turn, so the load
/// of the machine slows both and cancels out of the ratio. The look fails the test only when a frame costs a multiple
/// of the classic frame.
/// </para>
/// <para>
/// A second, absolute ceiling is far above the frame time of a loaded machine and catches an editor whose frames cost
/// a multiple of any look.
/// </para>
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.Performance)]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class SampleEditorLookPerformanceTests
{
	private const int ScrolledLines = 40;
	private const int FramesPerSample = 30;
	private const int Samples = 5;

	// The modern frame may cost this many classic frames; the two measure about the same on a quiet machine.
	private const double MaximumModernToClassicRatio = 3.0;

	// A scroll frame measures 15 to 60 ms on a machine under the load of a whole-solution run, so a frame past this took several times as long as any of those.
	private const double FrameCeilingMilliseconds = 250.0;

	[TestMethod]
	public async Task AFortyLineScrollFrame_OfTheModernLook_CostsAtMostAFewClassicFrames_AndNeitherPassesTheCeiling()
	{
		using var directory = new TemporaryDirectory("sample-");
		string path = Path.Combine(directory.Path, "long.lua");

		File.WriteAllLines(
			path,
			Enumerable.Range(0, 20_000).Select(index => $"local value_{index} = compute(\"item {index}\", {index} * 2) -- the line {index}")
		);

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SamplePane pane = await window.Workbench.Tabs.OpenAsync(path);

				double classic = double.MaxValue;
				double modern = double.MaxValue;

				// The first sample of each look realizes the lines and warms the code up, so only the fastest of the later samples counts.
				for (int sample = 0; sample <= Samples; sample++)
				{
					double classicFrame = MillisecondsPerFrame(window, pane, modern: false);
					double modernFrame = MillisecondsPerFrame(window, pane, modern: true);

					if (sample == 0)
						continue;

					classic = Math.Min(classic, classicFrame);
					modern = Math.Min(modern, modernFrame);
				}

				Console.WriteLine(
					$"scroll frame of {ScrolledLines} lines: classic {classic:F3} ms, modern {modern:F3} ms, ratio {modern / classic:F2}"
				);

				Assert.IsLessThan(FrameCeilingMilliseconds, classic, $"A classic scroll frame took {classic:F3} ms.");
				Assert.IsLessThan(FrameCeilingMilliseconds, modern, $"A modern scroll frame took {modern:F3} ms.");

				Assert.IsLessThan(
					MaximumModernToClassicRatio,
					modern / classic,
					$"A modern scroll frame took {modern:F3} ms against {classic:F3} ms for a classic one."
				);
			}
		);
	}

	// One sample: the frames of the look, timed after one untimed frame that lays the lines out for the look.
	private static double MillisecondsPerFrame(SampleWindow window, SamplePane pane, bool modern)
	{
		pane.Session.Look.IsModern = modern;
		Flush(window);

		double step = ScrolledLines * pane.Editor.TextArea.TextView.DefaultLineHeight;
		double start = 1000 * pane.Editor.TextArea.TextView.DefaultLineHeight;

		ScrollTo(pane, start);
		Flush(window);

		var stopwatch = Stopwatch.StartNew();

		for (int frame = 0; frame < FramesPerSample; frame++)
		{
			ScrollTo(pane, start + (frame % 2 * step));
			Flush(window);
		}

		stopwatch.Stop();

		return stopwatch.Elapsed.TotalMilliseconds / FramesPerSample;
	}

#if AVALONIA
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
#endif // AVALONIA
}
