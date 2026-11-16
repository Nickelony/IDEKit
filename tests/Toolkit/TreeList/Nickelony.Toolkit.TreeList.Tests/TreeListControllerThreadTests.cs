namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>A controller belongs to the thread that created it, whether the host passes a dispatcher or not.</summary>
[TestClass]
public sealed class TreeListControllerThreadTests
{
	private static DelegateTreeListSource<FakeNode, string> CreateSource()
	{
		return new(
			getKey: node => node.Name,
			getRoots: () => [TreeListTestHost.File("a"), TreeListTestHost.File("b")],
			getChildren: node => node.Children,
			keyComparer: StringComparer.Ordinal
		);
	}

	private static TreeListController<FakeNode, string> CreateController(
		DelegateTreeListSource<FakeNode, string> source,
		IUiDispatcher? dispatcher = null
	)
	{
		return new(
			source,
			new TreeListControllerHooks<FakeNode> { DescribeItem = node => new TreeListItemDescriptor(node.Name) },
			dispatcher: dispatcher
		);
	}

	[TestMethod]
	public async Task SourceChange_RaisedOnAPoolThreadWithNoDispatcher_IsAppliedOnTheCreatingThread()
	{
		int ownerThreadId = Environment.CurrentManagedThreadId;
		DelegateTreeListSource<FakeNode, string> source = CreateSource();

		using TreeListController<FakeNode, string> controller = CreateController(source);
		List<int> threadIds = [];
		controller.StateChanged += (_, _) => threadIds.Add(Environment.CurrentManagedThreadId);

		await Task.Run(() => source.RaiseItemsChanged(new ItemsChangedEventArgs<string>()));
		await TestPolling.UntilOnCallerContextAsync(() => threadIds.Count > 0, TestPolling.DefaultTimeout, "The change was not applied.");

		Assert.IsTrue(threadIds.All(id => id == ownerThreadId));
	}

	[TestMethod]
	public async Task DecorationsChange_RaisedOnAPoolThreadWithNoDispatcher_IsAppliedOnTheCreatingThread()
	{
		int ownerThreadId = Environment.CurrentManagedThreadId;
		FakeDecorationSource decorations = new();
		DelegateTreeListSource<FakeNode, string> source = CreateSource();

		using TreeListController<FakeNode, string> controller = new(
			source,
			new TreeListControllerHooks<FakeNode> { DescribeItem = node => new TreeListItemDescriptor(node.Name) },
			decorations: decorations
		);

		List<int> threadIds = [];
		controller.StateChanged += (_, _) => threadIds.Add(Environment.CurrentManagedThreadId);

		await Task.Run(decorations.Raise);
		await TestPolling.UntilOnCallerContextAsync(() => threadIds.Count > 0, TestPolling.DefaultTimeout, "The change was not applied.");

		Assert.IsTrue(threadIds.All(id => id == ownerThreadId));
	}

	[TestMethod]
	public async Task Constructor_OnAThreadWithoutASynchronizationContextAndWithNoDispatcher_ThrowsAndNamesTheRemedy()
	{
		DelegateTreeListSource<FakeNode, string> source = CreateSource();

		InvalidOperationException thrown = await Task.Run(() => Assert.ThrowsExactly<InvalidOperationException>(() => CreateController(source)));

		Assert.Contains("pass a dispatcher", thrown.Message);
	}

	[TestMethod]
	public async Task Constructor_OnAThreadWithoutASynchronizationContext_AcceptsAnExplicitDispatcherAndAppliesChangesOnItsThread()
	{
		DelegateTreeListSource<FakeNode, string> source = CreateSource();

		using DedicatedThreadDispatcher dispatcher = new();

		int dispatcherThreadId = dispatcher.Invoke(() => Environment.CurrentManagedThreadId);
		List<int> threadIds = [];

		using TreeListController<FakeNode, string> controller = await Task.Run(() => CreateController(source, dispatcher));

		controller.StateChanged += (_, _) => threadIds.Add(Environment.CurrentManagedThreadId);

		await Task.Run(() => source.RaiseItemsChanged(new ItemsChangedEventArgs<string>()));
		await dispatcher.InvokeAsync(() => { });

		Assert.IsTrue(threadIds.Count > 0);
		Assert.IsTrue(threadIds.All(id => id == dispatcherThreadId));
	}
}
