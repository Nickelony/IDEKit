using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Tabs;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class EditorTabCloserTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task CloseAsync_ACleanTab_ClosesWithoutAskingTheHost()
	{
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");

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
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");

		scene.Layout.Pin(a);

		EditorTabCloseResult result = await scene.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsFalse(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_ATabThatIsClosedAlready_ReportsNothingClosed()
	{
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");

		scene.Layout.Remove(a);

		EditorTabCloseResult result = await scene.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsEmpty(result.ClosedTabs);
	}

	[TestMethod]
	public async Task CloseAsync_TheLastTabOfAnUnsavedDocument_AsksTheHostAndClosesOnClose()
	{
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a", isDirty: true);

		EditorTabCloseResult result = await scene.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSame(a, Assert.ContainsSingle(scene.Asked));
		Assert.IsFalse(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_TheLastTabOfAnUnsavedDocument_StaysOpenOnKeep()
	{
		await using var scene = new Scene { Decision = EditorTabCloseDecision.Keep };

		EditorTab a = await scene.OpenAsync("a", isDirty: true);

		EditorTabCloseResult result = await scene.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.AreEqual(EditorTabCloseOutcome.Declined, result.Outcome);
		Assert.IsFalse(result.Succeeded);
		Assert.AreSame(a, result.DeclinedTab);
		Assert.IsEmpty(result.ClosedTabs);
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_ADocumentWithUnsavedChangesInTheStore_AsksTheHost()
	{
		await using var host = new CoordinatorTestHost();
		await using var scene = new Scene(host);

		DocumentSnapshot snapshot = await host.OpenViewAsync();

		await host.Coordinator.ReplaceAsync(new DocumentReplaceRequest(snapshot.Identity, "typed", snapshot.FileFormat), TestContext.CancellationToken);

		EditorTab tab = scene.Layout.Open(snapshot.DocumentUri, tag: "file");

		await scene.Closer.CloseAsync(tab, TestContext.CancellationToken);

		Assert.AreSame(tab, Assert.ContainsSingle(scene.Asked));
	}

	[TestMethod]
	public async Task CloseAsync_ATabWhoseDocumentAnotherTabStillShows_ClosesWithoutAsking()
	{
		await using var scene = new Scene();

		EditorTab first = await scene.OpenAsync("a", isDirty: true);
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
		await using var scene = new Scene();

		EditorTab p = await scene.OpenAsync("p");
		EditorTab a = await scene.OpenAsync("a");
		EditorTab b = await scene.OpenAsync("b");
		EditorTab c = await scene.OpenAsync("c");

		scene.Layout.Pin(p);

		EditorTabCloseResult result = await scene.Closer.CloseOthersAsync(b, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(new[] { a, c }, result.ClosedTabs);
		Assert.AreEqual("p b", Scene.Names(scene.Layout.ActiveGroup));
		Assert.AreSame(b, scene.Layout.ActiveTab);
	}

	[TestMethod]
	public async Task CloseOthersAsync_LeavesTheTabsOfOtherGroupsAlone()
	{
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");
		EditorTab b = await scene.OpenAsync("b");
		EditorTab beside = scene.Layout.Split(a, EditorSplitKind.Right, tag: "a2");

		EditorTabCloseResult result = await scene.Closer.CloseOthersAsync(a, TestContext.CancellationToken);

		Assert.AreSequenceEqual(new[] { b }, result.ClosedTabs);
		Assert.IsTrue(beside.IsOpen);
	}

	[TestMethod]
	public async Task CloseToTheRightAsync_ClosesTheUnpinnedTabsAfterTheTab()
	{
		await using var scene = new Scene();

		EditorTab p = await scene.OpenAsync("p");
		EditorTab q = await scene.OpenAsync("q");
		EditorTab a = await scene.OpenAsync("a");
		EditorTab b = await scene.OpenAsync("b");
		EditorTab c = await scene.OpenAsync("c");

		scene.Layout.Pin(p);
		scene.Layout.Pin(q);

		EditorTabCloseResult fromA = await scene.Closer.CloseToTheRightAsync(a, TestContext.CancellationToken);

		Assert.AreSequenceEqual(new[] { b, c }, fromA.ClosedTabs);

		EditorTabCloseResult fromP = await scene.Closer.CloseToTheRightAsync(p, TestContext.CancellationToken);

		Assert.AreSequenceEqual(new[] { a }, fromP.ClosedTabs);
		Assert.AreEqual("p q", Scene.Names(scene.Layout.ActiveGroup), "A pinned tab to the right of the tab stays open.");
	}

	[TestMethod]
	public async Task CloseSavedAsync_ClosesTheTabsWithNoUnsavedChanges()
	{
		await using var scene = new Scene();

		EditorTab p = await scene.OpenAsync("p");
		EditorTab dirty = await scene.OpenAsync("dirty", isDirty: true);
		EditorTab clean = await scene.OpenAsync("clean");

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
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");
		EditorTab b = await scene.OpenAsync("b");
		EditorTab beside = scene.Layout.Split(a, EditorSplitKind.Right, tag: "a2");

		EditorTabCloseResult result = await scene.Closer.CloseSavedAsync(a.Group, TestContext.CancellationToken);

		Assert.AreSequenceEqual(new[] { a, b }, result.ClosedTabs);
		Assert.IsTrue(beside.IsOpen);
		Assert.AreSame(beside.Group, scene.Layout.MainArea.Root);
	}

	[TestMethod]
	public async Task CloseAllAsync_ClosesTheUnpinnedTabsOfTheGroup()
	{
		await using var scene = new Scene();

		EditorTab p = await scene.OpenAsync("p");
		EditorTab a = await scene.OpenAsync("a");
		EditorTab b = await scene.OpenAsync("b");

		scene.Layout.Pin(p);

		EditorTabCloseResult result = await scene.Closer.CloseAllAsync(scene.Layout.ActiveGroup, cancellationToken: TestContext.CancellationToken);

		Assert.AreSequenceEqual(new[] { a, b }, result.ClosedTabs);
		Assert.AreSame(p, scene.Layout.ActiveTab);
	}

	[TestMethod]
	public async Task CloseAllAsync_WithIncludePinned_ClosesThePinnedTabsToo()
	{
		await using var scene = new Scene();

		EditorTab p = await scene.OpenAsync("p");

		scene.Layout.Pin(p);

		EditorTabCloseResult result = await scene.Closer.CloseAllAsync(includePinned: true, cancellationToken: TestContext.CancellationToken);

		Assert.AreSame(p, Assert.ContainsSingle(result.ClosedTabs));
		Assert.IsNull(scene.Layout.ActiveTab);
	}

	[TestMethod]
	public async Task CloseAllAsync_WithNoGroup_ClosesEveryGroupAndLeavesOneEmptyGroup()
	{
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");
		EditorTab beside = scene.Layout.Split(a, EditorSplitKind.Down, tag: "a2");

		EditorTabCloseResult result = await scene.Closer.CloseAllAsync(cancellationToken: TestContext.CancellationToken);

		Assert.HasCount(2, result.ClosedTabs);
		Assert.IsFalse(beside.IsOpen);
		Assert.IsEmpty(Assert.ContainsSingle(scene.Layout.Groups).Tabs);
	}

	[TestMethod]
	public async Task ARefusal_StopsTheCloseAtThatTab_AndKeepsTheTabsAfterIt()
	{
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");
		EditorTab dirty = await scene.OpenAsync("dirty", isDirty: true);
		EditorTab c = await scene.OpenAsync("c");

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
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a", isDirty: true);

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
		await using var scene = new Scene { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = await scene.OpenAsync("a", isDirty: true);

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
		await using var scene = new Scene { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = await scene.OpenAsync("a", isDirty: true);
		EditorTab b = await scene.OpenAsync("b", isDirty: true);

		Task<EditorTabCloseResult> first = scene.Closer.CloseAsync(a, TestContext.CancellationToken);
		Task<EditorTabCloseResult> second = scene.Closer.CloseAsync(b, TestContext.CancellationToken);

		Assert.AreSame(a, Assert.ContainsSingle(scene.Asked));

		scene.Answer.SetResult(EditorTabCloseDecision.Close);

		Assert.IsTrue((await first).Succeeded);
		Assert.IsTrue((await second).Succeeded);
		Assert.AreSequenceEqual(new[] { a, b }, scene.Asked);
	}

	[TestMethod]
	public async Task ATabThatClosedWhileTheOperationWaited_IsSkipped()
	{
		await using var scene = new Scene { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = await scene.OpenAsync("a", isDirty: true);
		EditorTab b = await scene.OpenAsync("b");

		Task<EditorTabCloseResult> closing = scene.Closer.CloseAllAsync(cancellationToken: TestContext.CancellationToken);

		scene.Layout.Remove(b);
		scene.Answer.SetResult(EditorTabCloseDecision.Close);

		EditorTabCloseResult result = await closing;

		Assert.AreSequenceEqual(new[] { a }, result.ClosedTabs);
	}

	[TestMethod]
	public async Task ACanceledToken_ReportsCanceledAndClosesNothing()
	{
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");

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
		await using var scene = new Scene { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab clean = await scene.OpenAsync("clean");
		EditorTab dirty = await scene.OpenAsync("dirty", isDirty: true);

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
		await using var scene = new Scene { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = await scene.OpenAsync("a", isDirty: true);
		EditorTab b = await scene.OpenAsync("b");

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
		await using var scene = new Scene { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = await scene.OpenAsync("a", isDirty: true);
		EditorTab b = await scene.OpenAsync("b");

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
		await using var scene = new Scene { Fault = new InvalidOperationException("The question failed.") };

		EditorTab a = await scene.OpenAsync("a", isDirty: true);
		EditorTab b = await scene.OpenAsync("b");

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => scene.Closer.CloseAsync(a, TestContext.CancellationToken));

		Assert.IsTrue(a.IsOpen);
		Assert.IsTrue((await scene.Closer.CloseAsync(b, TestContext.CancellationToken)).Succeeded);
	}

	[TestMethod]
	public async Task NullArguments_Throw()
	{
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");

		Assert.ThrowsExactly<ArgumentNullException>(() => scene.Closer.CloseAsync((EditorTab)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => scene.Closer.CloseAsync((IReadOnlyList<EditorTab>)null!));
		Assert.ThrowsExactly<ArgumentException>(() => scene.Closer.CloseAsync([a, null!]));
		Assert.ThrowsExactly<ArgumentNullException>(() => scene.Closer.CloseAreaAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => scene.Closer.CloseOthersAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => scene.Closer.CloseToTheRightAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorTabCloser(layout: null!, coordinator: scene.Coordinator, confirmCloseAsync: Scene.NeverAsked, dispatcher: scene.Dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorTabCloser(layout: scene.Layout, coordinator: null!, confirmCloseAsync: Scene.NeverAsked, dispatcher: scene.Dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorTabCloser(layout: scene.Layout, coordinator: scene.Coordinator, confirmCloseAsync: null!, dispatcher: scene.Dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorTabCloser(layout: scene.Layout, coordinator: scene.Coordinator, confirmCloseAsync: Scene.NeverAsked, dispatcher: null!));
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_ASetOfTabs_AsksOncePerUnsavedDocumentInTheOrderGiven()
	{
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a", isDirty: true);
		EditorTab b = await scene.OpenAsync("b", isDirty: true);
		EditorTab clean = await scene.OpenAsync("clean");
		EditorTab a2 = scene.Layout.Split(a, EditorSplitKind.Right, tag: "a2");

		EditorTabCloseResult result = await scene.Closer.CloseAsync([b, a, clean, a2], TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(new[] { b, a, clean, a2 }, result.ClosedTabs);
		Assert.AreSequenceEqual(new[] { b, a2 }, scene.Asked, "The tab that goes last carries a document away, so only it is asked about.");
		Assert.IsFalse(a.IsOpen);
		Assert.IsFalse(a2.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_ASetOfTabs_StopsAtTheTabThatTheHostKeeps()
	{
		await using var scene = new Scene { Decision = EditorTabCloseDecision.Keep };

		EditorTab a = await scene.OpenAsync("a");
		EditorTab b = await scene.OpenAsync("b", isDirty: true);
		EditorTab c = await scene.OpenAsync("c", isDirty: true);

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
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");

		scene.Layout.Remove(a);

		Assert.IsEmpty((await scene.Closer.CloseAsync([], TestContext.CancellationToken)).ClosedTabs);

		EditorTabCloseResult result = await scene.Closer.CloseAsync([a], TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsEmpty(result.ClosedTabs);
	}

	[TestMethod]
	public async Task CloseAreaAsync_ClosesEveryTabOfAFloatingAreaAndTheAreaLeaves()
	{
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");
		EditorTab b = await scene.OpenAsync("b", isDirty: true);
		EditorTab c = await scene.OpenAsync("c", isDirty: true);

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
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");
		EditorTab b = await scene.OpenAsync("b");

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
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");
		EditorTab b = await scene.OpenAsync("b");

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
		await using var scene = new Scene();

		EditorTab a = await scene.OpenAsync("a");
		EditorTab b = await scene.OpenAsync("b");
		EditorTab c = await scene.OpenAsync("c");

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
		await using var scene = new Scene { Decision = EditorTabCloseDecision.Keep };

		EditorTab a = await scene.OpenAsync("a");
		EditorTab b = await scene.OpenAsync("b", isDirty: true);
		EditorTab c = await scene.OpenAsync("c");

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

	// A layout over a coordinator with untitled documents that stand in for open files; a document is unsaved while its view holds pending edits.
	private sealed class Scene : IAsyncDisposable
	{
		private readonly CoordinatorTestHost? _ownedHost;
		private readonly CoordinatorTestHost _host;

		private int _viewCount;

		public Scene(CoordinatorTestHost? host = null)
		{
			_ownedHost = host is null ? new CoordinatorTestHost() : null;
			_host = host ?? _ownedHost!;

			Layout = new EditorLayout();
			Dispatcher = new FakeUiDispatcher();
			Closer = new EditorTabCloser(Layout, coordinator: _host.Coordinator, confirmCloseAsync: AskAsync, Dispatcher);
		}

		public EditorLayout Layout { get; }

		public EditorTabCloser Closer { get; }

		public FakeUiDispatcher Dispatcher { get; }

		public IDocumentViewCoordinator Coordinator => _host.Coordinator;

		public List<EditorTab> Asked { get; } = [];

		public EditorTabCloseDecision Decision { get; set; } = EditorTabCloseDecision.Close;

		public TaskCompletionSource<EditorTabCloseDecision>? Answer { get; set; }

		public Exception? Fault { get; set; }

		public static Task<EditorTabCloseDecision> NeverAsked(EditorTab tab, CancellationToken cancellationToken) =>
			throw new InvalidOperationException("The host was asked.");

		public async Task<EditorTab> OpenAsync(string name, bool isDirty = false)
		{
			var view = new FakeDocumentView($"view-{++_viewCount}");

			DocumentViewCoordinatorOpenResult created = await _host.Coordinator.CreateUntitledWithViewAsync(string.Empty, options: null, view);

			Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, created.Outcome);

			// A view that holds pending edits cannot attach, so the edits come after the attach.
			view.HasPendingEdits = isDirty;

			return Layout.Open(created.Snapshot!.DocumentUri, tag: name);
		}

		public static string Names(EditorGroup group) => string.Join(' ', group.Tabs.Select(tab => (string)tab.Tag!));

		public async ValueTask DisposeAsync()
		{
			Closer.Dispose();

			if (_ownedHost is not null)
				await _ownedHost.DisposeAsync();
		}

		private Task<EditorTabCloseDecision> AskAsync(EditorTab tab, CancellationToken cancellationToken)
		{
			Asked.Add(tab);

			if (Fault is not null)
				throw Fault;

			return Answer is { } answer ? answer.Task.WaitAsync(cancellationToken) : Task.FromResult(Decision);
		}
	}
}
