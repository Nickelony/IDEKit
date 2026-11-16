#if AVALONIA
namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Measures the frames of a tree list view that rebind every row on screen, so a frame that grows with the number of
/// rows of the tree shows up as a slower frame over a long tree than over a short one.
/// </summary>
/// <remarks>
/// A frame sets the properties of each realized row and lays the changed rows out, which costs the same for a tree
/// of any length because the view realizes only the rows in its viewport. Each test compares the frames of a long tree
/// with the frames of a short one in the same run, so the load of the machine scales both.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.Performance)]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class TreeListViewPerformanceTests
{
	private const int ViewportRows = 40;
	private const int FramesPerSample = 60;

	// Both trees fill the viewport, and the long one is a thousand times longer; a frame that follows the length of the tree
	// is far past any ratio, so the ratio only has to survive the noise of two samples of the same work.
	private const int ShortTreeRows = 100;
	private const int LongTreeRows = 100_000;
	private const int MaximumLongToShortRatio = 4;

	private static FakeViewNode[] Flat(int count) => [.. Enumerable.Range(0, count).Select(index => new FakeViewNode($"item{index}"))];

	[TestMethod]
	public void AScrollFrame_OfAViewportOfRows_CostsTheSameOverALongTree()
	{
		AssertFramesDoNotFollowTheRowCount(
			rowCount => new ViewTestHost(Flat(rowCount), height: ViewportRows * ViewTestHost.RowHeight),

			(host, frame) =>
			{
				host.View.HandleWheel(frame % 2 == 0 ? 1 : -1);
				host.UpdateLayout();
			},

			"A scroll frame"
		);
	}

	[TestMethod]
	public void AFrameThatMovesTheSelection_OfAViewportOfRows_CostsTheSameOverALongTree()
	{
		AssertFramesDoNotFollowTheRowCount(
			rowCount =>
			{
				var host = new ViewTestHost(Flat(rowCount), height: ViewportRows * ViewTestHost.RowHeight);

				host.Press(0);
				host.Release(0);

				return host;
			},

			(host, frame) =>
			{
				TreeListKeyKind key = frame % 2 == 0 ? TreeListKeyKind.Down : TreeListKeyKind.Up;

				_ = host.View.HandleKey(new TreeListKeyInput(key, Text: null, InputModifiers.None));
				host.UpdateLayout();
			},

			"A selection frame"
		);
	}

	[TestMethod]
	public void AFrameThatMovesTheDropIndicator_OfAViewportOfRows_CostsTheSameOverALongTree()
	{
		AssertFramesDoNotFollowTheRowCount(
			rowCount => new ViewTestHost(Flat(rowCount), height: ViewportRows * ViewTestHost.RowHeight, zonePolicy: DropZonePolicy.Reorderable),

			// The pointer moves between the upper and the lower half of two rows, so the line and the text beside it change place in every frame.
			(host, frame) =>
			{
				double y = (frame % 4 * ViewTestHost.RowHeight / 2.0) + 3.0;

				_ = host.View.HandleDragOver(
					new DropInput(
						DescriptorText: null,
						Files: ["C:\\x.txt"],
						Text: null,
						X: 100.0,
						y,
						Modifiers: InputModifiers.None,
						AllowedEffects: TransferEffects.Move | TransferEffects.Copy
					)
				);

				host.UpdateLayout();
			},

			"A drag frame"
		);
	}

	private static void AssertFramesDoNotFollowTheRowCount(Func<int, ViewTestHost> createHost, Action<ViewTestHost, int> frame, string frameName)
	{
		using ViewTestHost shortTree = createHost(ShortTreeRows);
		using ViewTestHost longTree = createHost(LongTreeRows);

		Action Frames(ViewTestHost host)
		{
			return () =>
			{
				for (int index = 0; index < FramesPerSample; index++)
					frame(host, index);
			};
		}

		// The first samples realize the rows and warm the code up, so only the fastest of the later ones counts.
		Frames(shortTree)();
		Frames(longTree)();

		TestMeasurements.AssertScalingBound(
			smallerWorkload: Frames(shortTree),
			largerWorkload: Frames(longTree),
			failureMessageFormat: frameName + " over a long tree took {0} for a sample, against {1} over a short one.",
			maximumFactor: MaximumLongToShortRatio,
			sampleCount: 7
		);
	}
}
