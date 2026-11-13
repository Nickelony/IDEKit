#if AVALONIATREELIST
namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIATREELIST

/// <summary>
/// Measures the frames of a tree list view that rebind every row on screen, so a change to how a row is styled shows up as a slower frame.
/// </summary>
/// <remarks>
/// A frame sets the properties of each realized row and lays the changed rows out. The budget is wide, because it only has to catch a frame that
/// grows by a multiple, and a run under heavy load can break it; rerun a failing test alone before reading it as a regression.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.Performance)]
#if !AVALONIATREELIST
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class TreeListViewPerformanceTests
{
	private const int ViewportRows = 40;
	private const int FramesPerSample = 60;

	private const double FrameBudgetMilliseconds = 20.0;

	private static FakeViewNode[] Flat(int count) => [.. Enumerable.Range(0, count).Select(index => new FakeViewNode($"item{index}"))];

	[TestMethod]
	public void AScrollFrame_OfAViewportOfRows_StaysWithinItsBudget()
	{
		using ViewTestHost host = new(Flat(100_000), height: ViewportRows * ViewTestHost.RowHeight);

		double perFrame = MillisecondsPerFrame(
			() =>
			{
				for (int frame = 0; frame < FramesPerSample; frame++)
				{
					host.View.HandleWheel(frame % 2 == 0 ? 1 : -1);
					host.UpdateLayout();
				}
			}
		);

		Assert.IsLessThan(FrameBudgetMilliseconds, perFrame, $"A scroll frame took {perFrame:F3} ms.");
		Console.WriteLine($"scroll frame: {perFrame:F3} ms for {ViewportRows} rows");
	}

	[TestMethod]
	public void AFrameThatMovesTheSelection_OfAViewportOfRows_StaysWithinItsBudget()
	{
		using ViewTestHost host = new(Flat(100_000), height: ViewportRows * ViewTestHost.RowHeight);

		host.Press(0);
		host.Release(0);

		double perFrame = MillisecondsPerFrame(
			() =>
			{
				for (int frame = 0; frame < FramesPerSample; frame++)
				{
					TreeListKeyKind key = frame % 2 == 0 ? TreeListKeyKind.Down : TreeListKeyKind.Up;

					_ = host.View.HandleKey(new TreeListKeyInput(key, Text: null, InputModifiers.None));
					host.UpdateLayout();
				}
			}
		);

		Assert.IsLessThan(FrameBudgetMilliseconds, perFrame, $"A selection frame took {perFrame:F3} ms.");
		Console.WriteLine($"selection frame: {perFrame:F3} ms for {ViewportRows} rows");
	}

	[TestMethod]
	public void AFrameThatMovesTheDropIndicator_OfAViewportOfRows_StaysWithinItsBudget()
	{
		using ViewTestHost host = new(Flat(100_000), height: ViewportRows * ViewTestHost.RowHeight, zonePolicy: DropZonePolicy.Reorderable);

		// The pointer moves between the upper and the lower half of two rows, so the line and the text beside it change place in every frame.
		double perFrame = MillisecondsPerFrame(
			() =>
			{
				for (int frame = 0; frame < FramesPerSample; frame++)
				{
					double y = ((frame % 4) * ViewTestHost.RowHeight / 2.0) + 3.0;

					_ = host.View.HandleDragOver(
						new DropInput(DescriptorText: null, Files: ["C:\\x.txt"], Text: null, X: 100.0, y, Modifiers: InputModifiers.None, AllowedEffects: TransferEffects.Move | TransferEffects.Copy)
					);

					host.UpdateLayout();
				}
			}
		);

		host.View.HandleDragLeave();

		Assert.IsLessThan(FrameBudgetMilliseconds, perFrame, $"A drag frame took {perFrame:F3} ms.");
		Console.WriteLine($"drop indicator frame: {perFrame:F3} ms for {ViewportRows} rows");
	}

	private static double MillisecondsPerFrame(Action frames)
	{
		// The first samples realize the rows and warm the code up, so only the fastest of the later ones counts.
		frames();
		return TestMeasurements.BestOf(frames, sampleCount: 7).TotalMilliseconds / FramesPerSample;
	}
}
