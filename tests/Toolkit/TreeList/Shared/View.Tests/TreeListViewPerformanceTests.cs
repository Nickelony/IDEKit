#if AVALONIA
namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Measures the frames of a tree list view that rebind every row on screen, so a frame that grows with the number
/// of rows of the tree shows up as a slower frame over a long tree than over a short one.
/// </summary>
/// <remarks>
/// A frame sets the properties of each realized row and lays the changed rows out, which costs the same for a tree
/// of any length because the view realizes only the rows in its viewport. Each test compares the frames of a long tree
/// with the frames of a short one in the same run, so the load of the machine scales both. The reload of a large expanded
/// workspace and the typing of a filter over it are bounded by a budget, and the reload also by the number of times the
/// view reads the rows, which is the one test of the class that the default run keeps.
/// </remarks>
[STATestClass]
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

	// The size of a workspace tree that a host reloads: five hundred folders with eleven files each, all of them expanded.
	private const int WorkspaceRoots = 500;
	private const int WorkspaceChildrenPerRoot = 11;
	private const int ReloadRows = WorkspaceRoots * (WorkspaceChildrenPerRoot + 1);

	// The budget is a tenth of the time that a reload took when the view read the rows once for each folder, and several times what it takes now.
	private static readonly TimeSpan s_reloadBudget = TimeSpan.FromMilliseconds(120.0);

	private static FakeViewNode[] Workspace() =>
		[
			.. Enumerable
				.Range(0, WorkspaceRoots)
				.Select(root =>
					new FakeViewNode(
						$"root{root}",
						[.. Enumerable.Range(0, WorkspaceChildrenPerRoot).Select(child => new FakeViewNode($"r{root}-c{child}.cs"))]
					)
				),
		];

	private static async Task<ViewTestHost> CreateExpandedWorkspaceAsync()
	{
		var host = new ViewTestHost(Workspace(), height: ViewportRows * ViewTestHost.RowHeight);

		foreach (FakeViewNode root in host.Roots.ToList())
			await host.Controller.ExpandAsync(root.Name);

		return host;
	}

	private static void ReloadRoots(ViewTestHost host)
	{
		host.Roots.Clear();
		host.Roots.AddRange(Workspace());

		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());
		host.UpdateLayout();
	}

	[TestMethod]
	public async Task AReloadOfAnExpandedWorkspace_RefreshesTheViewOnce()
	{
		using ViewTestHost host = await CreateExpandedWorkspaceAsync();

		int version = host.Controller.Version;

		ReloadRoots(host);

		Assert.AreEqual(ReloadRows, host.Controller.RowCount);
		Assert.AreEqual(version + 1, host.Controller.Version, "The controller tells the view to read the rows once for the whole reload.");
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public async Task AReloadOfAnExpandedWorkspace_FitsTheBudgetOfAFrameOrTwo()
	{
		using ViewTestHost host = await CreateExpandedWorkspaceAsync();

		TimeSpan best = TestMeasurements.BestOf(() => ReloadRoots(host), sampleCount: 5);

		Assert.IsLessThan(s_reloadBudget, best, $"A reload of {ReloadRows} rows took {best.TotalMilliseconds:F0} ms at best.");
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public async Task ATextTypedIntoTheFilter_OverAWorkspace_FitsTheBudgetOfAFrameOrTwo()
	{
		using ViewTestHost host = await CreateExpandedWorkspaceAsync();

		string[] steps = ["r", "r1", "r12", "r123", "r123-", "r123-c", "r123-c1"];

		TimeSpan best = TestMeasurements.BestOf(
			() =>
			{
				foreach (string step in steps)
				{
					host.Controller.SetFilterText(step);
					host.UpdateLayout();
				}

				host.Controller.ClearFilter();
				host.UpdateLayout();
			},

			sampleCount: 5
		);

		Assert.IsLessThan(s_reloadBudget, best, $"Typing {steps.Length} characters over {ReloadRows} rows took {best.TotalMilliseconds:F0} ms at best.");
	}

	private static FakeViewNode[] Flat(int count) => [.. Enumerable.Range(0, count).Select(index => new FakeViewNode($"item{index}"))];

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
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
	[TestCategory(TestCategories.Performance)]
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
	[TestCategory(TestCategories.Performance)]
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
						FilePaths: ["C:\\x.txt"],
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
