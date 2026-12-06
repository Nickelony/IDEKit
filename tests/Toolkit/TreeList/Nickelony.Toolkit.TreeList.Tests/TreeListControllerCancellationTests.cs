namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>Covers the token of the members that load the children of an item: a canceled call ends with the cancellation and leaves the loaded nodes.</summary>
[TestClass]
public sealed class TreeListControllerCancellationTests
{
	private readonly FakeNode _lib = TreeListTestHost.Folder("lib", TreeListTestHost.Folder("deep", TreeListTestHost.File("x.cs")), TreeListTestHost.File("a.cs"));
	private readonly FakeNode _docs = TreeListTestHost.Folder("docs", TreeListTestHost.File("readme"));
	private readonly List<Exception> _faults = [];

	private (GatedTreeListSource Source, TreeListController<FakeNode, string> Controller) Create()
	{
		GatedTreeListSource source = new([_lib, _docs]);

		TreeListController<FakeNode, string> controller = new(
			source,
			new TreeListControllerHooks<FakeNode> { DescribeItem = node => new TreeListItemDescriptor(node.Name) },
			editPolicy: new ScriptedEditPolicy(),
			reportFault: _faults.Add
		);

		return (source, controller);
	}

	private static string[] Labels(TreeListController<FakeNode, string> controller) =>
		[.. controller.GetRows(0, controller.RowCount).Select(row => row.Descriptor.Label)];

	[TestMethod]
	public async Task ExpandAsync_WithACanceledToken_ThrowsAndLoadsNothing()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using TreeListController<FakeNode, string> disposable = controller;

		await Assert.ThrowsAsync<OperationCanceledException>(() => controller.ExpandAsync("lib", new CancellationToken(canceled: true)));

		Assert.AreEqual(0, source.LoadCount);
		Assert.AreSequenceEqual(["lib", "docs"], Labels(controller));
	}

	[TestMethod]
	public async Task ExpandAsync_CanceledWhileTheChildrenLoad_ThrowsAndLeavesTheItemCollapsedSoTheNextExpandLoadsAgain()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using TreeListController<FakeNode, string> disposable = controller;
		using CancellationTokenSource cancel = new();

		Task expanding = controller.ExpandAsync("lib", cancel.Token);

		Assert.AreEqual(TreeListRowKind.Loading, controller.GetRows(1, 1)[0].Kind);

		cancel.Cancel();

		await Assert.ThrowsAsync<OperationCanceledException>(() => expanding);

		Assert.AreSequenceEqual(["lib", "docs"], Labels(controller), "The loading row goes with the canceled load.");
		Assert.IsEmpty(_faults, "A cancellation of the caller is no fault of the source.");

		Task again = controller.ExpandAsync("lib");

		source.Release(_lib);
		await again;

		Assert.AreEqual(2, source.LoadCount);
		Assert.AreSequenceEqual(["lib", "deep", "a.cs", "docs"], Labels(controller));
	}

	[TestMethod]
	public async Task ExpandAsync_TheLoadThatTheCallStartedHoldsATokenThatTheCallerCancels_AndTheLifetimeEndsToo()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using CancellationTokenSource cancel = new();

		Task expanding = controller.ExpandAsync("lib", cancel.Token);
		CancellationToken load = source.Tokens[0];

		Assert.IsFalse(load.IsCancellationRequested);

		controller.Dispose();

		Assert.IsTrue(load.IsCancellationRequested, "A load that the caller can cancel still ends with the controller.");

		await expanding.WaitAsync(TimeSpan.FromSeconds(5.0)).ContinueWith(static _ => { }, TaskScheduler.Default);
	}

	[TestMethod]
	public async Task ExpandAsync_WithoutAToken_StartsTheLoadOnTheLifetimeTokenAlone()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using TreeListController<FakeNode, string> disposable = controller;

		Task expanding = controller.ExpandAsync("lib");

		source.Release(_lib);
		await expanding;

		Assert.AreEqual(1, source.LoadCount);
		Assert.IsTrue(source.Tokens[0].CanBeCanceled);
	}

	[TestMethod]
	public async Task ExpandAsync_CanceledWhileItWaitsForALoadThatAnotherCallStarted_StopsWaitingAndLeavesTheLoadGoing()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using TreeListController<FakeNode, string> disposable = controller;
		using CancellationTokenSource cancel = new();

		Task first = controller.ExpandAsync("lib");
		Task second = controller.ExpandAsync("lib", cancel.Token);

		cancel.Cancel();

		await Assert.ThrowsAsync<OperationCanceledException>(() => second);

		Assert.AreEqual(1, source.LoadCount);

		source.Release(_lib);
		await first;

		Assert.AreSequenceEqual(["lib", "deep", "a.cs", "docs"], Labels(controller));
	}

	[TestMethod]
	public async Task ExpandSubtreeAsync_CanceledBetweenTheFolders_ThrowsAndKeepsWhatWasLoaded()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using TreeListController<FakeNode, string> disposable = controller;
		using CancellationTokenSource cancel = new();

		Task expanding = controller.ExpandSubtreeAsync("lib", cancel.Token);

		source.Release(_lib);

		// The load of the folder below waits for its answer when the token is canceled.
		await TestPolling.UntilOnCallerContextAsync(() => source.LoadCount == 2, TestPolling.DefaultTimeout, "The folder below did not start loading.");

		cancel.Cancel();

		await Assert.ThrowsAsync<OperationCanceledException>(() => expanding);

		Assert.AreSequenceEqual(["lib", "deep", "a.cs", "docs"], Labels(controller), "The folder that loaded stays expanded; the one that was canceled collapsed.");
	}

	[TestMethod]
	public async Task RevealAsync_Canceled_ThrowsAndSelectsNothing()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using TreeListController<FakeNode, string> disposable = controller;
		using CancellationTokenSource cancel = new();

		Task<int> revealing = controller.RevealAsync(["lib", "deep"], "x.cs", cancel.Token);

		source.Release(_lib);

		await TestPolling.UntilOnCallerContextAsync(() => source.LoadCount == 2, TestPolling.DefaultTimeout, "The second ancestor did not start loading.");

		cancel.Cancel();

		await Assert.ThrowsAsync<OperationCanceledException>(() => revealing);

		Assert.AreEqual(0, controller.SelectedCount);
		Assert.AreSequenceEqual(["lib", "deep", "a.cs", "docs"], Labels(controller));
	}

	[TestMethod]
	public async Task BeginCreateAsync_WithACanceledToken_ThrowsBeforeTheBoxOpens()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using TreeListController<FakeNode, string> disposable = controller;

		await Assert.ThrowsAsync<OperationCanceledException>(() => controller.BeginCreateAsync("lib", isContainer: false, new CancellationToken(canceled: true)));
		await Assert.ThrowsAsync<OperationCanceledException>(() => controller.BeginCreateInRootAsync(isContainer: false, new CancellationToken(canceled: true)));

		Assert.AreEqual(0, source.LoadCount);
		Assert.IsNull(controller.Edit);
	}

	[TestMethod]
	public async Task BeginCreateAsync_CanceledWhileTheParentLoads_Throws_AndOpensNoBox()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using TreeListController<FakeNode, string> disposable = controller;
		using CancellationTokenSource cancel = new();

		Task<bool> creating = controller.BeginCreateAsync("lib", isContainer: false, cancel.Token);

		cancel.Cancel();

		await Assert.ThrowsAsync<OperationCanceledException>(() => creating);

		Assert.IsNull(controller.Edit);
		Assert.AreEqual(1, source.LoadCount);
	}
}
