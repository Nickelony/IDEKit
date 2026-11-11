namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListControllerLoadingTests
{
	private readonly FakeNode _folder = TreeListTestHost.Folder("lib", TreeListTestHost.File("a.cs"), TreeListTestHost.File("b.cs"));
	private readonly List<Exception> _faults = [];

	private (GatedTreeListSource Source, TreeListController<FakeNode, string> Controller) Create()
	{
		GatedTreeListSource source = new([_folder, TreeListTestHost.File("readme")]);

		TreeListController<FakeNode, string> controller = new(
			source,
			new TreeListControllerHooks<FakeNode> { DescribeItem = node => new TreeListItemDescriptor(node.Name) },
			reportFault: _faults.Add
		);

		return (source, controller);
	}

	[TestMethod]
	public async Task Expand_WhileTheChildrenLoad_ShowsALoadingRowThenTheChildren()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using TreeListController<FakeNode, string> disposable = controller;

		Task expanding = controller.ExpandAsync("lib");
		IReadOnlyList<TreeListRow> loading = controller.GetRows(0, 5);

		Assert.AreEqual(TreeListRowKind.Loading, loading[1].Kind);
		Assert.AreEqual("Loading...", loading[1].Descriptor.Label);

		source.Release(_folder);
		await expanding;

		CollectionAssert.AreEqual(new[] { "lib", "a.cs", "b.cs", "readme" }, controller.GetRows(0, 5).Select(row => row.Descriptor.Label).ToArray());
	}

	[TestMethod]
	public async Task AFailedLoad_ShowsAnErrorRowAndReportsTheFault()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using TreeListController<FakeNode, string> disposable = controller;

		Task expanding = controller.ExpandAsync("lib");
		source.Fail(_folder, new IOException("disk gone"));
		await expanding;

		TreeListRow error = controller.GetRows(1, 1)[0];

		Assert.AreEqual(TreeListRowKind.Error, error.Kind);
		Assert.AreEqual("disk gone", error.Descriptor.Tooltip);
		Assert.HasCount(1, _faults);
	}

	[TestMethod]
	public async Task ExpandingAgainAfterAFailure_RetriesTheLoad()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using TreeListController<FakeNode, string> disposable = controller;
		Task first = controller.ExpandAsync("lib");
		source.Fail(_folder, new IOException("disk gone"));
		await first;

		controller.Collapse("lib");
		Task second = controller.ExpandAsync("lib");
		source.Release(_folder);
		await second;

		Assert.AreEqual(2, source.LoadCount);
		Assert.AreEqual(TreeListRowKind.Item, controller.GetRows(1, 1)[0].Kind);
	}

	[TestMethod]
	public async Task AnAnswerForAnItemThatWasInvalidatedMeanwhile_IsDropped()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		using TreeListController<FakeNode, string> disposable = controller;
		Task expanding = controller.ExpandAsync("lib");

		source.RaiseChanged(new ItemsChangedEventArgs<string>("lib"));
		source.Release(_folder);
		await expanding;

		Assert.AreEqual(2, source.LoadCount);
		Assert.AreEqual(TreeListRowKind.Loading, controller.GetRows(1, 1)[0].Kind);

		Task second = controller.ExpandAsync("lib");
		source.Release(_folder);
		await second;

		Assert.AreEqual("a.cs", controller.GetRows(1, 1)[0].Descriptor.Label);
	}

	[TestMethod]
	public async Task Dispose_CancelsTheLoadsInFlightWithoutAFault()
	{
		(GatedTreeListSource source, TreeListController<FakeNode, string> controller) = Create();
		Task expanding = controller.ExpandAsync("lib");

		controller.Dispose();
		source.Release(_folder);
		await expanding;

		Assert.IsEmpty(_faults);
	}
}
