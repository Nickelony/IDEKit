namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListControllerFilterSourceTests
{
	private readonly List<Exception> _faults = [];

	private static FakeIndexedTreeListSource CreateSource()
	{
		return new(
			[
				TreeListTestHost.Folder(
					"src",
					TreeListTestHost.Folder("core", TreeListTestHost.File("parser.cs"), TreeListTestHost.File("lexer.cs")),
					TreeListTestHost.File("main.cs")
				),

				TreeListTestHost.Folder("docs", TreeListTestHost.File("guide.md")),
				TreeListTestHost.File("license"),
			]
		);
	}

	private TreeListController<FakeNode, string> CreateController(ITreeListSource<FakeNode, string> source) =>
		new(source, new TreeListControllerHooks<FakeNode> { DescribeItem = node => new TreeListItemDescriptor(node.Name) { IsContainer = node.IsFolder } }, reportFault: _faults.Add);

	private static string[] Layout(TreeListController<FakeNode, string> controller) =>
		[.. controller.GetRows(0, controller.RowCount).Select(row => new string(' ', row.Depth * 2) + row.Descriptor.Label)];

	private static Task UntilLayoutAsync(TreeListController<FakeNode, string> controller, params string[] expected) =>
		TestPolling.UntilAsync(() => Layout(controller).SequenceEqual(expected), TestPolling.DefaultTimeout, $"Expected [{string.Join(", ", expected)}] but saw [{string.Join(", ", Layout(controller))}].");

	[TestMethod]
	public async Task AModeChange_SearchesTheSourceAgainWithTheNewMode()
	{
		FakeIndexedTreeListSource source = CreateSource();
		source.FindByWalking();

		using TreeListController<FakeNode, string> controller = CreateController(source);

		controller.SetFilterText("parser");

		await TestPolling.UntilAsync(() => source.Queries.Count == 1, TestPolling.DefaultTimeout);

		controller.SetFilterMode(TreeListFilterMode.Fuzzy);

		await TestPolling.UntilAsync(() => source.Queries.Count == 2, TestPolling.DefaultTimeout);

		Assert.AreEqual(new TreeListFilterQuery("parser", TreeListFilterMode.Substring), source.Queries[0]);
		Assert.AreEqual(new TreeListFilterQuery("parser", TreeListFilterMode.Fuzzy), source.Queries[1]);
		Assert.IsTrue(source.Searches[0].Token.IsCancellationRequested);
	}

	[TestMethod]
	public async Task AFilterText_LoadsTheFoldersAboveAMatchThatWasNeverOpened_AndShowsIt()
	{
		FakeIndexedTreeListSource source = CreateSource();
		source.FindByWalking();

		using TreeListController<FakeNode, string> controller = CreateController(source);

		CollectionAssert.AreEqual(new[] { "src", "docs", "license" }, Layout(controller));

		controller.SetFilterText("parser");

		await UntilLayoutAsync(controller, "src", "  core", "    parser.cs");

		CollectionAssert.AreEqual(new[] { "src", "core" }, source.Listed.ToArray());
		Assert.IsEmpty(_faults);
	}

	[TestMethod]
	public async Task TheFilter_LeavesTheExpandStateAsItWas_SoClearingShowsTheTreeAsBefore()
	{
		FakeIndexedTreeListSource source = CreateSource();
		source.FindByWalking();

		using TreeListController<FakeNode, string> controller = CreateController(source);

		await controller.ExpandAsync("docs");

		controller.SetFilterText("parser");
		await UntilLayoutAsync(controller, "src", "  core", "    parser.cs");

		controller.ClearFilter();

		CollectionAssert.AreEqual(new[] { "src", "docs", "  guide.md", "license" }, Layout(controller));
		Assert.IsFalse(controller.GetRows(0, 1)[0].IsExpanded);
	}

	[TestMethod]
	public async Task AMatchInAFolderThatIsLoadedAlready_NeedsNoLoad()
	{
		FakeIndexedTreeListSource source = CreateSource();
		source.FindByWalking();

		using TreeListController<FakeNode, string> controller = CreateController(source);

		await controller.ExpandAsync("docs");
		source.Listed.Clear();

		controller.SetFilterText("guide");

		await UntilLayoutAsync(controller, "docs", "  guide.md");

		Assert.IsEmpty(source.Listed);
	}

	[TestMethod]
	public async Task EachSearch_RunsOnceForTheTextThatIsSet()
	{
		FakeIndexedTreeListSource source = CreateSource();
		source.FindByWalking();

		using TreeListController<FakeNode, string> controller = CreateController(source);

		controller.SetFilterText("pars");
		controller.SetFilterText("pars");
		controller.SetFilterText("parser");

		await UntilLayoutAsync(controller, "src", "  core", "    parser.cs");

		CollectionAssert.AreEqual(new[] { "pars", "parser" }, source.Searches.Select(search => search.Text).ToArray());
	}

	[TestMethod]
	public async Task ANewText_CancelsTheSearchOfTheOldOne()
	{
		FakeIndexedTreeListSource source = CreateSource();
		TaskCompletionSource<IReadOnlyList<TreeListFilterMatch<string>>> gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int calls = 0;

		source.Finder = (_, _) => ++calls == 1 ? gate.Task : Task.FromResult<IReadOnlyList<TreeListFilterMatch<string>>>([]);

		using TreeListController<FakeNode, string> controller = CreateController(source);

		controller.SetFilterText("a");
		await TestPolling.UntilAsync(() => source.Searches.Count == 1, TestPolling.DefaultTimeout);

		controller.SetFilterText("ab");

		Assert.IsTrue(source.Searches[0].Token.IsCancellationRequested);

		gate.SetResult([new TreeListFilterMatch<string>("parser.cs", ["src", "core"])]);

		await TestPolling.UntilAsync(() => source.Searches.Count == 2, TestPolling.DefaultTimeout);
		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.IsEmpty(source.Listed, "The old search found a match, but its text is gone, so no folder loads for it.");
	}

	[TestMethod]
	public async Task ClearingTheFilter_CancelsTheSearchInFlight()
	{
		FakeIndexedTreeListSource source = CreateSource();
		TaskCompletionSource<IReadOnlyList<TreeListFilterMatch<string>>> gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

		source.Finder = (_, _) => gate.Task;

		using TreeListController<FakeNode, string> controller = CreateController(source);

		controller.SetFilterText("parser");
		await TestPolling.UntilAsync(() => source.Searches.Count == 1, TestPolling.DefaultTimeout);

		controller.ClearFilter();

		Assert.IsTrue(source.Searches[0].Token.IsCancellationRequested);

		gate.SetResult([new TreeListFilterMatch<string>("parser.cs", ["src", "core"])]);

		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.IsEmpty(source.Listed);
		CollectionAssert.AreEqual(new[] { "src", "docs", "license" }, Layout(controller));
	}

	[TestMethod]
	public async Task DisposingTheController_CancelsTheSearchInFlight()
	{
		FakeIndexedTreeListSource source = CreateSource();
		TaskCompletionSource<IReadOnlyList<TreeListFilterMatch<string>>> gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

		source.Finder = (_, _) => gate.Task;

		TreeListController<FakeNode, string> controller = CreateController(source);

		controller.SetFilterText("parser");
		await TestPolling.UntilAsync(() => source.Searches.Count == 1, TestPolling.DefaultTimeout);

		controller.Dispose();

		Assert.IsTrue(source.Searches[0].Token.IsCancellationRequested);
	}

	[TestMethod]
	public async Task AKeyThatNamesNoRow_IsSkippedAndTheLevelsBelowStillLoad()
	{
		FakeIndexedTreeListSource source = CreateSource();

		source.Finder = (_, _) => Task.FromResult<IReadOnlyList<TreeListFilterMatch<string>>>([new TreeListFilterMatch<string>("parser.cs", ["src", "folded", "core"])]);

		using TreeListController<FakeNode, string> controller = CreateController(source);

		controller.SetFilterText("parser");

		await UntilLayoutAsync(controller, "src", "  core", "    parser.cs");
	}

	[TestMethod]
	public async Task ASearchThatFails_ReportsTheFaultAndKeepsTheFilterOfTheLoadedRows()
	{
		FakeIndexedTreeListSource source = CreateSource();

		source.Finder = (_, _) => throw new InvalidOperationException("The index is gone.");

		using TreeListController<FakeNode, string> controller = CreateController(source);

		await controller.ExpandAsync("docs");

		controller.SetFilterText("guide");

		await TestPolling.UntilAsync(() => _faults.Count == 1, TestPolling.DefaultTimeout);

		Assert.AreEqual("The index is gone.", _faults[0].Message);
		CollectionAssert.AreEqual(new[] { "docs", "  guide.md" }, Layout(controller));
	}

	[TestMethod]
	public async Task ASearchThatFindsNothing_ChangesNothing()
	{
		FakeIndexedTreeListSource source = CreateSource();

		using TreeListController<FakeNode, string> controller = CreateController(source);

		controller.SetFilterText("nothing");

		await TestPolling.UntilAsync(() => source.Searches.Count == 1, TestPolling.DefaultTimeout);
		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.IsEmpty(controller.GetRows(0, controller.RowCount));
		Assert.IsEmpty(source.Listed);
		Assert.IsEmpty(_faults);
	}

	[TestMethod]
	public async Task ASelectedMatch_StaysInViewWhenTheFilterClears()
	{
		FakeIndexedTreeListSource source = CreateSource();
		source.FindByWalking();

		using TreeListController<FakeNode, string> controller = CreateController(source);

		controller.SetFilterText(".cs");
		await UntilLayoutAsync(controller, "src", "  core", "    parser.cs", "    lexer.cs", "  main.cs");

		controller.SelectRow(4, InputModifiers.None);
		controller.ClearFilter();

		CollectionAssert.AreEqual(new[] { "src", "  core", "  main.cs", "docs", "license" }, Layout(controller));
	}

	[TestMethod]
	public void ASourceWithoutTheContract_IsFilteredAsBefore()
	{
		using TreeListTestHost host = new([TreeListTestHost.Folder("a", TreeListTestHost.File("x.cs")), TreeListTestHost.File("y")]);

		host.Controller.SetFilterText("x.cs");

		CollectionAssert.AreEqual(new[] { "a", "  x.cs" }, host.Layout());
	}
}
