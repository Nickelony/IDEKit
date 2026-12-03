using Nickelony.CodeKit.LanguageFeatures.Controllers.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class HierarchyTreeTests
{
	private static readonly DocumentUri s_uri = TestDocumentUris.Of("tree.lua");

	private static HierarchyItem Item(string name)
	{
		return new(
			name,
			kind: DocumentSymbolKind.Function,
			documentUri: s_uri,
			range: new TextPositionRange(new TextPosition(0, 0), new TextPosition(1, 0)),
			selectionRange: default
		);
	}

	private static HierarchyRequest Request() => new(s_uri, "text", 0);

	private static TextPositionRange Site(int line) => new(new TextPosition(line, 1), new TextPosition(line, 4));

	[TestMethod]
	public async Task OpenCallsAsync_PreparesTheRootsAndLoadsNothingBelowThem()
	{
		var provider = new FakeProvider();
		provider.Prepared.Add(Item("root"));

		HierarchyTree tree = await HierarchyTree.OpenCallsAsync(
			provider,
			request: Request(),
			direction: HierarchyDirection.IncomingCalls,
			cancellationToken: TestContext.CancellationToken
		);

		HierarchyNode root = Assert.ContainsSingle(tree.Roots);

		Assert.AreEqual("root", root.Item.Name);
		Assert.AreEqual(HierarchyDirection.IncomingCalls, tree.Direction);
		Assert.AreEqual(0, root.Depth);
		Assert.IsNull(root.Parent);
		Assert.IsNull(root.Children);
		Assert.IsFalse(root.IsExpanded);
		Assert.AreEqual(0, provider.Expansions);

		Assert.AreSequenceEqual([root], [.. tree.VisibleNodes]);
	}

	[TestMethod]
	public async Task OpenCallsAsync_WithoutAPreparedItem_HasNoRoots()
	{
		HierarchyTree tree = await HierarchyTree.OpenCallsAsync(
			provider: new FakeProvider(),
			request: Request(),
			direction: HierarchyDirection.OutgoingCalls,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsEmpty(tree.Roots);
		Assert.IsEmpty(tree.VisibleNodes);
	}

	[TestMethod]
	public async Task ExpandAsync_AsksOneLevelAtATime_AndShowsTheChildrenBelowTheirParent()
	{
		var provider = new FakeProvider();
		provider.Prepared.Add(Item("root"));

		provider.Incoming["root"] = [new HierarchyCall(Item("a"), [Site(3)]), new HierarchyCall(Item("b"), [])];
		provider.Incoming["a"] = [new HierarchyCall(Item("c"), [])];

		HierarchyTree tree = await HierarchyTree.OpenCallsAsync(
			provider,
			request: Request(),
			direction: HierarchyDirection.IncomingCalls,
			cancellationToken: TestContext.CancellationToken
		);

		HierarchyNode root = tree.Roots[0];

		Assert.IsTrue(await tree.ExpandAsync(root, TestContext.CancellationToken));
		Assert.AreEqual(1, provider.Expansions);

		Assert.AreSequenceEqual(["root", "a", "b"], [.. tree.VisibleNodes.Select(node => node.Item.Name)]);

		Assert.AreEqual(Site(3), Assert.ContainsSingle(root.Children![0].CallRanges));
		Assert.AreEqual(1, root.Children[0].Depth);
		Assert.AreSame(root, root.Children[0].Parent);

		Assert.IsTrue(await tree.ExpandAsync(root.Children[0], TestContext.CancellationToken));
		Assert.AreEqual(2, provider.Expansions);

		Assert.AreSequenceEqual(["root", "a", "c", "b"], [.. tree.VisibleNodes.Select(node => node.Item.Name)]);
	}

	[TestMethod]
	public async Task Collapse_HidesTheChildren_AndExpandingAgainSendsNoRequest()
	{
		var provider = new FakeProvider();
		provider.Prepared.Add(Item("root"));
		provider.Incoming["root"] = [new HierarchyCall(Item("a"), [])];

		HierarchyTree tree = await HierarchyTree.OpenCallsAsync(
			provider,
			request: Request(),
			direction: HierarchyDirection.IncomingCalls,
			cancellationToken: TestContext.CancellationToken
		);

		HierarchyNode root = tree.Roots[0];

		await tree.ExpandAsync(root, TestContext.CancellationToken);
		tree.Collapse(root);

		Assert.IsFalse(root.IsExpanded);
		Assert.HasCount(1, tree.VisibleNodes);

		await tree.ExpandAsync(root, TestContext.CancellationToken);

		Assert.IsTrue(root.IsExpanded);
		Assert.HasCount(2, tree.VisibleNodes);
		Assert.AreEqual(1, provider.Expansions);
	}

	[TestMethod]
	public async Task ExpandAsync_ANodeWithNothingBelowIt_ExpandsToAnEmptyList()
	{
		var provider = new FakeProvider();
		provider.Prepared.Add(Item("root"));
		provider.Outgoing["root"] = [];

		HierarchyTree tree = await HierarchyTree.OpenCallsAsync(
			provider,
			request: Request(),
			direction: HierarchyDirection.OutgoingCalls,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsTrue(await tree.ExpandAsync(tree.Roots[0], TestContext.CancellationToken));
		Assert.IsEmpty(tree.Roots[0].Children!);
		Assert.HasCount(1, tree.VisibleNodes);
	}

	[TestMethod]
	public async Task ExpandAsync_WithoutAnAnswer_StaysCollapsedAndAsksAgainOnTheNextCall()
	{
		var provider = new FakeProvider();
		provider.Prepared.Add(Item("root"));

		HierarchyTree tree = await HierarchyTree.OpenCallsAsync(
			provider,
			request: Request(),
			direction: HierarchyDirection.IncomingCalls,
			cancellationToken: TestContext.CancellationToken
		);

		HierarchyNode root = tree.Roots[0];

		Assert.IsFalse(await tree.ExpandAsync(root, TestContext.CancellationToken));
		Assert.IsNull(root.Children);
		Assert.IsFalse(root.IsExpanded);
		Assert.IsFalse(root.IsLoading);

		provider.Incoming["root"] = [new HierarchyCall(Item("a"), [])];

		Assert.IsTrue(await tree.ExpandAsync(root, TestContext.CancellationToken));
		Assert.AreEqual(2, provider.Expansions);
	}

	[TestMethod]
	public async Task ExpandAsync_WhileTheNodeLoads_JoinsTheRequestInsteadOfSendingAnother()
	{
		var provider = new FakeProvider { Gate = new TaskCompletionSource() };
		provider.Prepared.Add(Item("root"));
		provider.Incoming["root"] = [new HierarchyCall(Item("a"), [])];

		HierarchyTree tree = await HierarchyTree.OpenCallsAsync(
			provider,
			request: Request(),
			direction: HierarchyDirection.IncomingCalls,
			cancellationToken: TestContext.CancellationToken
		);

		HierarchyNode root = tree.Roots[0];

		Task<bool> first = tree.ExpandAsync(root, TestContext.CancellationToken);
		Task<bool> second = tree.ExpandAsync(root, TestContext.CancellationToken);

		Assert.IsTrue(root.IsLoading);
		Assert.IsFalse(first.IsCompleted);

		provider.Gate.SetResult();

		Assert.IsTrue(await first);
		Assert.IsTrue(await second);
		Assert.IsFalse(root.IsLoading);
		Assert.AreEqual(1, provider.Expansions);
	}

	[TestMethod]
	public async Task ExpandAsync_RaisesChangedWhenLoadingStartsAndWhenTheChildrenArrive()
	{
		var provider = new FakeProvider();
		provider.Prepared.Add(Item("root"));
		provider.Incoming["root"] = [new HierarchyCall(Item("a"), [])];

		HierarchyTree tree = await HierarchyTree.OpenCallsAsync(
			provider,
			request: Request(),
			direction: HierarchyDirection.IncomingCalls,
			cancellationToken: TestContext.CancellationToken
		);

		var loadingStates = new List<bool>();
		tree.Changed += (_, _) => loadingStates.Add(tree.Roots[0].IsLoading);

		await tree.ExpandAsync(tree.Roots[0], TestContext.CancellationToken);
		tree.Collapse(tree.Roots[0]);

		Assert.AreSequenceEqual([true, false, false], loadingStates);
	}

	[TestMethod]
	public async Task ExpandAsync_ACanceledRequest_ThrowsAndLeavesTheNodeToAskAgain()
	{
		var provider = new FakeProvider { Gate = new TaskCompletionSource() };
		provider.Prepared.Add(Item("root"));

		HierarchyTree tree = await HierarchyTree.OpenCallsAsync(
			provider,
			request: Request(),
			direction: HierarchyDirection.IncomingCalls,
			cancellationToken: TestContext.CancellationToken
		);

		HierarchyNode root = tree.Roots[0];

		var loadingStates = new List<bool>();
		tree.Changed += (_, _) => loadingStates.Add(root.IsLoading);

		using var cancellation = new CancellationTokenSource();
		Task<bool> expansion = tree.ExpandAsync(root, cancellation.Token);

		await cancellation.CancelAsync();
		provider.Gate.SetCanceled(cancellation.Token);

		await Assert.ThrowsAsync<OperationCanceledException>(() => expansion);
		Assert.IsFalse(root.IsLoading);
		Assert.IsNull(root.Children);

		// The end of the load is announced, so a view that showed a loading indicator removes it.
		Assert.AreSequenceEqual([true, false], loadingStates);
	}

	[TestMethod]
	public async Task ExpandAsync_AFailedRequestAndAThrowingChangedHandler_ThrowsTheFailureOfTheRequest()
	{
		var provider = new FakeProvider { Gate = new TaskCompletionSource() };
		provider.Prepared.Add(Item("root"));

		HierarchyTree tree = await HierarchyTree.OpenCallsAsync(
			provider,
			request: Request(),
			direction: HierarchyDirection.IncomingCalls,
			cancellationToken: TestContext.CancellationToken
		);

		HierarchyNode root = tree.Roots[0];
		int raised = 0;

		// The first notification announces the load, and the second ends it.
		tree.Changed += (_, _) =>
		{
			if (++raised == 2)
				throw new FormatException("The handler failed.");
		};

		Task<bool> expansion = tree.ExpandAsync(root, TestContext.CancellationToken);
		provider.Gate.SetException(new InvalidOperationException("The server failed."));

		InvalidOperationException failure = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => expansion);

		Assert.AreEqual("The server failed.", failure.Message);
		Assert.AreEqual(2, raised);
		Assert.IsFalse(root.IsLoading);
	}

	[TestMethod]
	public async Task OpenTypesAsync_ListsTheSupertypesOrTheSubtypesBelowEachItem()
	{
		var provider = new FakeProvider();
		provider.Prepared.Add(Item("Dog"));

		provider.Supertypes["Dog"] = [Item("Animal")];
		provider.Subtypes["Dog"] = [Item("Puppy"), Item("Hound")];

		HierarchyTree supertypes = await HierarchyTree.OpenTypesAsync(
			provider,
			request: Request(),
			direction: HierarchyDirection.Supertypes,
			cancellationToken: TestContext.CancellationToken
		);

		HierarchyTree subtypes = await HierarchyTree.OpenTypesAsync(
			provider,
			request: Request(),
			direction: HierarchyDirection.Subtypes,
			cancellationToken: TestContext.CancellationToken
		);

		await supertypes.ExpandAsync(supertypes.Roots[0], TestContext.CancellationToken);
		await subtypes.ExpandAsync(subtypes.Roots[0], TestContext.CancellationToken);

		Assert.AreSequenceEqual(["Dog", "Animal"], [.. supertypes.VisibleNodes.Select(node => node.Item.Name)]);
		Assert.AreSequenceEqual(["Dog", "Puppy", "Hound"], [.. subtypes.VisibleNodes.Select(node => node.Item.Name)]);

		Assert.IsEmpty(supertypes.Roots[0].Children![0].CallRanges);
	}

	[TestMethod]
	public async Task OpenCallsAsync_AndOpenTypesAsync_RejectAHierarchyDirectionOfTheOtherFamilyAndNullArguments()
	{
		var provider = new FakeProvider();

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => HierarchyTree.OpenCallsAsync(provider, Request(), HierarchyDirection.Subtypes));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => HierarchyTree.OpenTypesAsync(provider, Request(), HierarchyDirection.IncomingCalls));
		await Assert.ThrowsAsync<ArgumentNullException>(() => HierarchyTree.OpenCallsAsync(null!, Request(), HierarchyDirection.IncomingCalls));
		await Assert.ThrowsAsync<ArgumentNullException>(() => HierarchyTree.OpenTypesAsync(provider, null!, HierarchyDirection.Subtypes));
	}

	public TestContext TestContext { get; set; } = null!;

	private sealed class FakeProvider : ICallHierarchyProvider, ITypeHierarchyProvider
	{
		public List<HierarchyItem> Prepared { get; } = [];

		public Dictionary<string, IReadOnlyList<HierarchyCall>> Incoming { get; } = [];

		public Dictionary<string, IReadOnlyList<HierarchyCall>> Outgoing { get; } = [];

		public Dictionary<string, IReadOnlyList<HierarchyItem>> Supertypes { get; } = [];

		public Dictionary<string, IReadOnlyList<HierarchyItem>> Subtypes { get; } = [];

		public TaskCompletionSource? Gate { get; init; }

		public int Expansions { get; private set; }

		public Task<IReadOnlyList<HierarchyItem>> PrepareCallHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default)
		{
			return Task.FromResult<IReadOnlyList<HierarchyItem>>(Prepared);
		}

		public Task<IReadOnlyList<HierarchyItem>> PrepareTypeHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default)
		{
			return Task.FromResult<IReadOnlyList<HierarchyItem>>(Prepared);
		}

		public Task<IReadOnlyList<HierarchyCall>?> GetIncomingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default) =>
			AnswerAsync(Incoming, item);

		public Task<IReadOnlyList<HierarchyCall>?> GetOutgoingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default) =>
			AnswerAsync(Outgoing, item);

		public Task<IReadOnlyList<HierarchyItem>?> GetSupertypesAsync(HierarchyItem item, CancellationToken cancellationToken = default) =>
			AnswerAsync(Supertypes, item);

		public Task<IReadOnlyList<HierarchyItem>?> GetSubtypesAsync(HierarchyItem item, CancellationToken cancellationToken = default) =>
			AnswerAsync(Subtypes, item);

		private async Task<IReadOnlyList<T>?> AnswerAsync<T>(Dictionary<string, IReadOnlyList<T>> answers, HierarchyItem item)
		{
			Expansions++;

			if (Gate is not null)
				await Gate.Task.ConfigureAwait(false);

			return answers.TryGetValue(item.Name, out IReadOnlyList<T>? answer) ? answer : null;
		}
	}
}
