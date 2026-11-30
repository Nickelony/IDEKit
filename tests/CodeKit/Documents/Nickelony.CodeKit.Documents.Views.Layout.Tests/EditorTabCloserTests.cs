using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Layout.Tests;

[TestClass]
public sealed class EditorTabCloserTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task CloseAsync_ACleanTab_ClosesWithoutAskingTheHost()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");

		EditorTabCloseResult result = await scene.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.AreEqual(EditorTabCloseOutcome.Closed, result.Outcome);
		Assert.IsTrue(result.Succeeded);
		Assert.AreSame(a, Assert.ContainsSingle(result.ClosedTabs));
		Assert.IsNull(result.DeclinedTab);
		Assert.IsFalse(a.IsOpen);
		Assert.IsEmpty(scene.Asked);
	}

	[TestMethod]
	public async Task CloseAsync_APinnedTab_ClosesIt()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");

		scene.Layout.Pin(a);

		EditorTabCloseResult result = await scene.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsFalse(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_ATabThatIsClosedAlready_ReportsNothingClosed()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");

		scene.Layout.Remove(a);

		EditorTabCloseResult result = await scene.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsEmpty(result.ClosedTabs);
	}

	[TestMethod]
	public async Task CloseAsync_TheLastTabOfAnUnsavedDocument_AsksTheHostAndClosesOnClose()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a", isDirty: true);

		EditorTabCloseResult result = await scene.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSame(a, Assert.ContainsSingle(scene.Asked));
		Assert.IsFalse(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_TheLastTabOfAnUnsavedDocument_StaysOpenOnKeep()
	{
		using var scene = new Scene { Decision = EditorTabCloseDecision.Keep };

		EditorTab a = scene.Open("a", isDirty: true);

		EditorTabCloseResult result = await scene.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.AreEqual(EditorTabCloseOutcome.Declined, result.Outcome);
		Assert.IsFalse(result.Succeeded);
		Assert.AreSame(a, result.DeclinedTab);
		Assert.IsEmpty(result.ClosedTabs);
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_AsksTheHookAboutTheDocumentOfTheTab()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b", isDirty: true);

		await scene.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.AreEqual(a.DocumentUri, Assert.ContainsSingle(scene.Probed));
		Assert.IsEmpty(scene.Asked);

		await scene.Closer.CloseAsync(b, TestContext.CancellationToken);

		Assert.AreSame(b, Assert.ContainsSingle(scene.Asked));
	}

	[TestMethod]
	public async Task CloseAsync_ATabWhoseDocumentAnotherTabStillShows_ClosesWithoutAsking()
	{
		using var scene = new Scene();

		EditorTab first = scene.Open("a", isDirty: true);
		EditorTab beside = scene.Layout.Split(first, EditorSplitKind.Right, tag: "a2");

		EditorTabCloseResult closeFirst = await scene.Closer.CloseAsync(first, TestContext.CancellationToken);

		Assert.IsTrue(closeFirst.Succeeded);
		Assert.IsEmpty(scene.Asked);

		await scene.Closer.CloseAsync(beside, TestContext.CancellationToken);

		Assert.AreSame(beside, Assert.ContainsSingle(scene.Asked));
	}

	[TestMethod]
	public async Task CloseOthersAsync_ClosesTheUnpinnedTabsOfTheGroupAndKeepsTheRest()
	{
		using var scene = new Scene();

		EditorTab p = scene.Open("p");
		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");
		EditorTab c = scene.Open("c");

		scene.Layout.Pin(p);

		EditorTabCloseResult result = await scene.Closer.CloseOthersAsync(b, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual([a, c], result.ClosedTabs);
		Assert.AreEqual("p b", Scene.Names(scene.Layout.ActiveGroup));
		Assert.AreSame(b, scene.Layout.ActiveTab);
	}

	[TestMethod]
	public async Task CloseOthersAsync_LeavesTheTabsOfOtherGroupsAlone()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");
		EditorTab beside = scene.Layout.Split(a, EditorSplitKind.Right, tag: "a2");

		EditorTabCloseResult result = await scene.Closer.CloseOthersAsync(a, TestContext.CancellationToken);

		Assert.AreSequenceEqual([b], result.ClosedTabs);
		Assert.IsTrue(beside.IsOpen);
	}

	[TestMethod]
	public async Task CloseToTheRightAsync_ClosesTheUnpinnedTabsAfterTheTab()
	{
		using var scene = new Scene();

		EditorTab p = scene.Open("p");
		EditorTab q = scene.Open("q");
		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");
		EditorTab c = scene.Open("c");

		scene.Layout.Pin(p);
		scene.Layout.Pin(q);

		EditorTabCloseResult fromA = await scene.Closer.CloseToTheRightAsync(a, TestContext.CancellationToken);

		Assert.AreSequenceEqual([b, c], fromA.ClosedTabs);

		EditorTabCloseResult fromP = await scene.Closer.CloseToTheRightAsync(p, TestContext.CancellationToken);

		Assert.AreSequenceEqual([a], fromP.ClosedTabs);
		Assert.AreEqual("p q", Scene.Names(scene.Layout.ActiveGroup), "A pinned tab to the right of the tab stays open.");
	}

	[TestMethod]
	public async Task CloseSavedAsync_ClosesTheTabsWithNoUnsavedChanges()
	{
		using var scene = new Scene();

		EditorTab p = scene.Open("p");
		EditorTab dirty = scene.Open("dirty", isDirty: true);
		EditorTab clean = scene.Open("clean");

		scene.Layout.Pin(p);

		EditorTabCloseResult result = await scene.Closer.CloseSavedAsync(cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSame(clean, Assert.ContainsSingle(result.ClosedTabs));
		Assert.AreEqual("p dirty", Scene.Names(scene.Layout.ActiveGroup));
		Assert.IsTrue(dirty.IsOpen);
		Assert.IsEmpty(scene.Asked);
	}

	[TestMethod]
	public async Task CloseSavedAsync_WithAGroup_LeavesTheOtherGroupsAlone()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");
		EditorTab beside = scene.Layout.Split(a, EditorSplitKind.Right, tag: "a2");

		EditorTabCloseResult result = await scene.Closer.CloseSavedAsync(a.Group, TestContext.CancellationToken);

		Assert.AreSequenceEqual([a, b], result.ClosedTabs);
		Assert.IsTrue(beside.IsOpen);
		Assert.AreSame(beside.Group, scene.Layout.MainArea.Root);
	}

	[TestMethod]
	public async Task CloseAllAsync_ClosesTheUnpinnedTabsOfTheGroup()
	{
		using var scene = new Scene();

		EditorTab p = scene.Open("p");
		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		scene.Layout.Pin(p);

		EditorTabCloseResult result = await scene.Closer.CloseAllAsync(scene.Layout.ActiveGroup, cancellationToken: TestContext.CancellationToken);

		Assert.AreSequenceEqual([a, b], result.ClosedTabs);
		Assert.AreSame(p, scene.Layout.ActiveTab);
	}

	[TestMethod]
	public async Task CloseAllAsync_WithIncludePinned_ClosesThePinnedTabsToo()
	{
		using var scene = new Scene();

		EditorTab p = scene.Open("p");

		scene.Layout.Pin(p);

		EditorTabCloseResult result = await scene.Closer.CloseAllAsync(includePinned: true, cancellationToken: TestContext.CancellationToken);

		Assert.AreSame(p, Assert.ContainsSingle(result.ClosedTabs));
		Assert.IsNull(scene.Layout.ActiveTab);
	}

	[TestMethod]
	public async Task CloseAllAsync_WithNoGroup_ClosesEveryGroupAndLeavesOneEmptyGroup()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");
		EditorTab beside = scene.Layout.Split(a, EditorSplitKind.Down, tag: "a2");

		EditorTabCloseResult result = await scene.Closer.CloseAllAsync(cancellationToken: TestContext.CancellationToken);

		Assert.HasCount(2, result.ClosedTabs);
		Assert.IsFalse(beside.IsOpen);
		Assert.IsEmpty(Assert.ContainsSingle(scene.Layout.Groups).Tabs);
	}

	[TestMethod]
	public async Task ARefusal_StopsTheCloseAtThatTab_AndKeepsTheTabsAfterIt()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");
		EditorTab dirty = scene.Open("dirty", isDirty: true);
		EditorTab c = scene.Open("c");

		scene.Decision = EditorTabCloseDecision.Keep;

		EditorTabCloseResult result = await scene.Closer.CloseAllAsync(cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(EditorTabCloseOutcome.Declined, result.Outcome);
		Assert.AreSame(dirty, result.DeclinedTab);
		Assert.AreSame(a, Assert.ContainsSingle(result.ClosedTabs));
		Assert.IsTrue(dirty.IsOpen);
		Assert.IsTrue(c.IsOpen);
	}

	[TestMethod]
	public async Task TheHost_IsAskedOnceForTheLastTabOfADocumentThatSeveralGroupsShow()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a", isDirty: true);

		scene.Layout.Split(a, EditorSplitKind.Right, tag: "a2");
		scene.Layout.Split(a, EditorSplitKind.Down, tag: "a3");

		EditorTabCloseResult result = await scene.Closer.CloseAllAsync(cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.HasCount(3, result.ClosedTabs);
		Assert.HasCount(1, scene.Asked);
	}

	[TestMethod]
	public async Task TheHost_IsCalledOnTheDispatcher_AndAnAwaitedAnswerNeverBlocksIt()
	{
		using var scene = new Scene { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = scene.Open("a", isDirty: true);

		Task<EditorTabCloseResult> closing = scene.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.IsFalse(closing.IsCompleted);
		Assert.IsTrue(a.IsOpen);

		scene.Answer.SetResult(EditorTabCloseDecision.Close);

		Assert.IsTrue((await closing).Succeeded);
		Assert.IsFalse(a.IsOpen);
	}

	[TestMethod]
	public async Task Operations_RunOneAfterAnother_SoTheHostIsNeverAskedTwiceAtOnce()
	{
		using var scene = new Scene { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = scene.Open("a", isDirty: true);
		EditorTab b = scene.Open("b", isDirty: true);

		Task<EditorTabCloseResult> first = scene.Closer.CloseAsync(a, TestContext.CancellationToken);
		Task<EditorTabCloseResult> second = scene.Closer.CloseAsync(b, TestContext.CancellationToken);

		Assert.AreSame(a, Assert.ContainsSingle(scene.Asked));

		scene.Answer.SetResult(EditorTabCloseDecision.Close);

		Assert.IsTrue((await first).Succeeded);
		Assert.IsTrue((await second).Succeeded);
		Assert.AreSequenceEqual([a, b], scene.Asked);
	}

	[TestMethod]
	public async Task ATabThatClosedWhileTheOperationWaited_IsSkipped()
	{
		using var scene = new Scene { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = scene.Open("a", isDirty: true);
		EditorTab b = scene.Open("b");

		Task<EditorTabCloseResult> closing = scene.Closer.CloseAllAsync(cancellationToken: TestContext.CancellationToken);

		scene.Layout.Remove(b);
		scene.Answer.SetResult(EditorTabCloseDecision.Close);

		EditorTabCloseResult result = await closing;

		Assert.AreSequenceEqual([a], result.ClosedTabs);
	}

	[TestMethod]
	public async Task ACanceledToken_ReportsCanceledAndClosesNothing()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");

		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		EditorTabCloseResult result = await scene.Closer.CloseAsync(a, cancellation.Token);

		Assert.AreEqual(EditorTabCloseOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(result.ClosedTabs);
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public async Task ATokenCanceledWhileTheHostIsAsked_ReportsCanceledAndKeepsTheTab()
	{
		using var scene = new Scene { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab clean = scene.Open("clean");
		EditorTab dirty = scene.Open("dirty", isDirty: true);

		using var cancellation = new CancellationTokenSource();

		Task<EditorTabCloseResult> closing = scene.Closer.CloseAllAsync(cancellationToken: cancellation.Token);

		Assert.AreSame(dirty, Assert.ContainsSingle(scene.Asked));

		await cancellation.CancelAsync();

		EditorTabCloseResult result = await closing;

		Assert.AreEqual(EditorTabCloseOutcome.Canceled, result.Outcome);
		Assert.AreSame(clean, Assert.ContainsSingle(result.ClosedTabs));
		Assert.IsTrue(dirty.IsOpen);
	}

	[TestMethod]
	public async Task ACloseThatWaitsBehindAnother_ReportsCanceledWhenItsTokenIsCanceled()
	{
		using var scene = new Scene { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = scene.Open("a", isDirty: true);
		EditorTab b = scene.Open("b");

		using var cancellation = new CancellationTokenSource();

		Task<EditorTabCloseResult> first = scene.Closer.CloseAsync(a, TestContext.CancellationToken);
		Task<EditorTabCloseResult> waiting = scene.Closer.CloseAsync(b, cancellation.Token);

		await cancellation.CancelAsync();

		Assert.AreEqual(EditorTabCloseOutcome.Canceled, (await waiting).Outcome);
		Assert.IsTrue(b.IsOpen);

		scene.Answer.SetResult(EditorTabCloseDecision.Close);

		Assert.IsTrue((await first).Succeeded);
	}

	[TestMethod]
	public async Task Dispose_EndsTheRunningOperationAsCanceled_AndRefusesTheNext()
	{
		using var scene = new Scene { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = scene.Open("a", isDirty: true);
		EditorTab b = scene.Open("b");

		Task<EditorTabCloseResult> closing = scene.Closer.CloseAsync(a, TestContext.CancellationToken);
		Task<EditorTabCloseResult> waiting = scene.Closer.CloseAsync(b, TestContext.CancellationToken);

		scene.Closer.Dispose();

		Assert.AreEqual(EditorTabCloseOutcome.Canceled, (await waiting).Outcome);

		scene.Answer.SetResult(EditorTabCloseDecision.Close);

		Assert.AreEqual(EditorTabCloseOutcome.Canceled, (await closing).Outcome);
		Assert.IsTrue(a.IsOpen);
		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => scene.Closer.CloseAsync(b, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task AFaultOfTheHost_ReachesTheCaller_AndTheNextOperationRuns()
	{
		using var scene = new Scene { Fault = new InvalidOperationException("The question failed.") };

		EditorTab a = scene.Open("a", isDirty: true);
		EditorTab b = scene.Open("b");

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => scene.Closer.CloseAsync(a, TestContext.CancellationToken));

		Assert.IsTrue(a.IsOpen);
		Assert.IsTrue((await scene.Closer.CloseAsync(b, TestContext.CancellationToken)).Succeeded);
	}

	[TestMethod]
	public async Task NullArguments_Throw()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");

		Assert.ThrowsExactly<ArgumentNullException>(() => scene.Closer.CloseAsync((EditorTab)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => scene.Closer.CloseAsync((IReadOnlyList<EditorTab>)null!));
		Assert.ThrowsExactly<ArgumentException>(() => scene.Closer.CloseAsync([a, null!]));
		Assert.ThrowsExactly<ArgumentNullException>(() => scene.Closer.CloseAreaAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => scene.Closer.CloseOthersAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => scene.Closer.CloseToTheRightAsync(null!));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new EditorTabCloser(layout: null!, hasUnsavedChanges: scene.HasUnsavedChanges, confirmCloseAsync: Scene.NeverAsked, dispatcher: scene.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new EditorTabCloser(layout: scene.Layout, hasUnsavedChanges: null!, confirmCloseAsync: Scene.NeverAsked, dispatcher: scene.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new EditorTabCloser(layout: scene.Layout, hasUnsavedChanges: scene.HasUnsavedChanges, confirmCloseAsync: null!, dispatcher: scene.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new EditorTabCloser(layout: scene.Layout, hasUnsavedChanges: scene.HasUnsavedChanges, confirmCloseAsync: Scene.NeverAsked, dispatcher: null!)
		);

		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_ASetOfTabs_AsksOncePerUnsavedDocumentInTheOrderGiven()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a", isDirty: true);
		EditorTab b = scene.Open("b", isDirty: true);
		EditorTab clean = scene.Open("clean");
		EditorTab a2 = scene.Layout.Split(a, EditorSplitKind.Right, tag: "a2");

		EditorTabCloseResult result = await scene.Closer.CloseAsync([b, a, clean, a2], TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual([b, a, clean, a2], result.ClosedTabs);
		Assert.AreSequenceEqual([b, a2], scene.Asked, "The tab that goes last carries a document away, so only it is asked about.");
		Assert.IsFalse(a.IsOpen);
		Assert.IsFalse(a2.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_ASetOfTabs_StopsAtTheTabThatTheHostKeeps()
	{
		using var scene = new Scene { Decision = EditorTabCloseDecision.Keep };

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b", isDirty: true);
		EditorTab c = scene.Open("c", isDirty: true);

		EditorTabCloseResult result = await scene.Closer.CloseAsync([a, b, c], TestContext.CancellationToken);

		Assert.AreEqual(EditorTabCloseOutcome.Declined, result.Outcome);
		Assert.AreSame(b, result.DeclinedTab);
		Assert.AreSame(a, Assert.ContainsSingle(result.ClosedTabs));
		Assert.AreSame(b, Assert.ContainsSingle(scene.Asked), "The tabs after the declined one are not asked about.");
		Assert.IsTrue(b.IsOpen);
		Assert.IsTrue(c.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_AnEmptySetOrClosedTabs_ClosesNothing()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");

		scene.Layout.Remove(a);

		Assert.IsEmpty((await scene.Closer.CloseAsync([], TestContext.CancellationToken)).ClosedTabs);

		EditorTabCloseResult result = await scene.Closer.CloseAsync([a], TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsEmpty(result.ClosedTabs);
	}

	[TestMethod]
	public async Task CloseAreaAsync_ClosesEveryTabOfAFloatingAreaAndTheAreaLeaves()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b", isDirty: true);
		EditorTab c = scene.Open("c", isDirty: true);

		EditorArea area = scene.Layout.Float(b);

		scene.Layout.Move(c, (EditorGroup)area.Root);

		EditorGroup beside = scene.Layout.Split(tab: c, kind: EditorSplitKind.Right, tag: "beside", documentUri: c.DocumentUri).Group!;

		Assert.AreSame(area, beside.Area);

		EditorTabCloseResult result = await scene.Closer.CloseAreaAsync(area, cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.HasCount(3, result.ClosedTabs);
		Assert.IsEmpty(scene.Layout.FloatingAreas);
		Assert.AreSame(a, Assert.ContainsSingle(scene.Layout.Groups.SelectMany(group => group.Tabs)));
		Assert.AreEqual(2, scene.Asked.Count, "One question for each unsaved document.");
	}

	[TestMethod]
	public async Task CloseAreaAsync_AnAreaThatLeftTheLayout_ClosesNothingInTheAreaItsGroupMovedTo()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		scene.Layout.Pin(b);

		EditorArea area = scene.Layout.Float(b);
		var floated = (EditorGroup)area.Root;

		scene.Layout.MoveGroup(floated, a.Group!, EditorSplitKind.Right);

		Assert.IsEmpty(scene.Layout.FloatingAreas);
		Assert.IsEmpty(area.Groups);

		EditorTabCloseResult result = await scene.Closer.CloseAreaAsync(area, includePinned: true, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsEmpty(result.ClosedTabs);
		Assert.IsTrue(a.IsOpen);
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	public async Task CloseAreaAsync_AnAreaOfAnotherLayout_ClosesNothing()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		var other = new EditorLayout();

		EditorTab foreign = other.Open(a.DocumentUri, tag: "foreign");
		EditorArea area = other.MainArea;

		EditorTabCloseResult result = await scene.Closer.CloseAreaAsync(area, includePinned: true, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsEmpty(result.ClosedTabs);
		Assert.IsTrue(foreign.IsOpen);
		Assert.IsTrue(a.IsOpen);
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	public async Task CloseAreaAsync_KeepsThePinnedTabsUnlessAskedToCloseThem()
	{
		using var scene = new Scene();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");
		EditorTab c = scene.Open("c");

		scene.Layout.Pin(c);

		EditorArea area = scene.Layout.Float(b);

		scene.Layout.Move(c, (EditorGroup)area.Root);

		EditorTabCloseResult kept = await scene.Closer.CloseAreaAsync(area, cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(kept.Succeeded);
		Assert.AreSame(b, Assert.ContainsSingle(kept.ClosedTabs));
		Assert.AreSame(area, Assert.ContainsSingle(scene.Layout.FloatingAreas));
		Assert.IsTrue(c.IsOpen);

		EditorTabCloseResult all = await scene.Closer.CloseAreaAsync(area, includePinned: true, TestContext.CancellationToken);

		Assert.AreSame(c, Assert.ContainsSingle(all.ClosedTabs));
		Assert.IsEmpty(scene.Layout.FloatingAreas);
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAreaAsync_StopsWhenTheHostKeepsAnUnsavedDocument()
	{
		using var scene = new Scene { Decision = EditorTabCloseDecision.Keep };

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b", isDirty: true);
		EditorTab c = scene.Open("c");

		EditorArea area = scene.Layout.Float(b);

		scene.Layout.Move(c, (EditorGroup)area.Root);

		EditorTabCloseResult result = await scene.Closer.CloseAreaAsync(area, cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(EditorTabCloseOutcome.Declined, result.Outcome);
		Assert.AreSame(b, result.DeclinedTab);
		Assert.IsEmpty(result.ClosedTabs);
		Assert.AreSame(area, Assert.ContainsSingle(scene.Layout.FloatingAreas));
		Assert.IsTrue(c.IsOpen);
		Assert.IsTrue(a.IsOpen);
	}

	// A layout over documents that stand in for open files; a document is unsaved while the scene lists it.
	private sealed class Scene : IDisposable
	{
		private readonly HashSet<DocumentUri> _unsaved = [];

		private int _documentCount;

		public Scene()
		{
			Layout = new EditorLayout();
			Dispatcher = new FakeUiDispatcher();
			Closer = new EditorTabCloser(Layout, hasUnsavedChanges: HasUnsavedChanges, confirmCloseAsync: AskAsync, Dispatcher);
		}

		public EditorLayout Layout { get; }

		public EditorTabCloser Closer { get; }

		public FakeUiDispatcher Dispatcher { get; }

		public List<EditorTab> Asked { get; } = [];

		public List<DocumentUri> Probed { get; } = [];

		public EditorTabCloseDecision Decision { get; set; } = EditorTabCloseDecision.Close;

		public TaskCompletionSource<EditorTabCloseDecision>? Answer { get; set; }

		public Exception? Fault { get; set; }

		public static Task<EditorTabCloseDecision> NeverAsked(EditorTab tab, CancellationToken cancellationToken) =>
			throw new InvalidOperationException("The host was asked.");

		public bool HasUnsavedChanges(DocumentUri documentUri)
		{
			Probed.Add(documentUri);

			return _unsaved.Contains(documentUri);
		}

		public EditorTab Open(string name, bool isDirty = false)
		{
			DocumentUri documentUri = TestDocumentUris.Of($"document-{++_documentCount}");

			if (isDirty)
				_ = _unsaved.Add(documentUri);

			return Layout.Open(documentUri, tag: name);
		}

		public static string Names(EditorGroup group) => string.Join(' ', group.Tabs.Select(tab => (string)tab.Tag!));

		public void Dispose() => Closer.Dispose();

		private Task<EditorTabCloseDecision> AskAsync(EditorTab tab, CancellationToken cancellationToken)
		{
			Asked.Add(tab);

			if (Fault is not null)
				throw Fault;

			return Answer is { } answer ? answer.Task.WaitAsync(cancellationToken) : Task.FromResult(Decision);
		}
	}
}
