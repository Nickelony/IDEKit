using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.EditorGroups.Tests;

[TestClass]
public sealed class EditorTabCloserTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task CloseAsync_ACleanTab_ClosesWithoutAskingTheHost()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");

		EditorTabCloseResult result = await host.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.AreEqual(EditorTabCloseOutcome.Closed, result.Outcome);
		Assert.IsTrue(result.Succeeded);
		Assert.AreSame(a, Assert.ContainsSingle(result.ClosedTabs));
		Assert.IsNull(result.DeclinedTab);
		Assert.IsFalse(a.IsOpen);
		Assert.IsEmpty(host.Asked);
	}

	[TestMethod]
	public async Task CloseAsync_APinnedTab_ClosesIt()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");

		host.Layout.Pin(a);

		EditorTabCloseResult result = await host.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsFalse(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_ATabThatIsClosedAlready_ReportsNothingClosed()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");

		host.Layout.Remove(a);

		EditorTabCloseResult result = await host.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsEmpty(result.ClosedTabs);
	}

	[TestMethod]
	public async Task CloseAsync_TheLastTabOfAnUnsavedDocument_AsksTheHostAndClosesOnClose()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a", isDirty: true);

		EditorTabCloseResult result = await host.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSame(a, Assert.ContainsSingle(host.Asked));
		Assert.IsFalse(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_TheLastTabOfAnUnsavedDocument_StaysOpenOnKeep()
	{
		using var host = new CloserTestHost { Decision = EditorTabCloseDecision.Keep };

		EditorTab a = host.Open("a", isDirty: true);

		EditorTabCloseResult result = await host.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.AreEqual(EditorTabCloseOutcome.Declined, result.Outcome);
		Assert.IsFalse(result.Succeeded);
		Assert.AreSame(a, result.DeclinedTab);
		Assert.IsEmpty(result.ClosedTabs);
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_AsksTheHookAboutTheDocumentOfTheTab()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");
		EditorTab b = host.Open("b", isDirty: true);

		await host.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.AreEqual(a.DocumentUri, Assert.ContainsSingle(host.Probed));
		Assert.IsEmpty(host.Asked);

		await host.Closer.CloseAsync(b, TestContext.CancellationToken);

		Assert.AreSame(b, Assert.ContainsSingle(host.Asked));
	}

	[TestMethod]
	public async Task CloseAsync_ATabWhoseDocumentAnotherTabStillShows_ClosesWithoutAsking()
	{
		using var host = new CloserTestHost();

		EditorTab first = host.Open("a", isDirty: true);
		EditorTab beside = host.Layout.Split(first, EditorSplitDirection.Right, tag: "a2");

		EditorTabCloseResult closeFirst = await host.Closer.CloseAsync(first, TestContext.CancellationToken);

		Assert.IsTrue(closeFirst.Succeeded);
		Assert.IsEmpty(host.Asked);

		await host.Closer.CloseAsync(beside, TestContext.CancellationToken);

		Assert.AreSame(beside, Assert.ContainsSingle(host.Asked));
	}

	[TestMethod]
	public async Task CloseOthersAsync_ClosesTheUnpinnedTabsOfTheGroupAndKeepsTheRest()
	{
		using var host = new CloserTestHost();

		EditorTab p = host.Open("p");
		EditorTab a = host.Open("a");
		EditorTab b = host.Open("b");
		EditorTab c = host.Open("c");

		host.Layout.Pin(p);

		EditorTabCloseResult result = await host.Closer.CloseOthersAsync(b, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual([a, c], result.ClosedTabs);
		Assert.AreEqual("p b", CloserTestHost.Names(host.Layout.ActiveGroup));
		Assert.AreSame(b, host.Layout.ActiveTab);
	}

	[TestMethod]
	public async Task CloseOthersAsync_LeavesTheTabsOfOtherGroupsAlone()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");
		EditorTab b = host.Open("b");
		EditorTab beside = host.Layout.Split(a, EditorSplitDirection.Right, tag: "a2");

		EditorTabCloseResult result = await host.Closer.CloseOthersAsync(a, TestContext.CancellationToken);

		Assert.AreSequenceEqual([b], result.ClosedTabs);
		Assert.IsTrue(beside.IsOpen);
	}

	[TestMethod]
	public async Task CloseToTheRightAsync_ClosesTheUnpinnedTabsAfterTheTab()
	{
		using var host = new CloserTestHost();

		EditorTab p = host.Open("p");
		EditorTab q = host.Open("q");
		EditorTab a = host.Open("a");
		EditorTab b = host.Open("b");
		EditorTab c = host.Open("c");

		host.Layout.Pin(p);
		host.Layout.Pin(q);

		EditorTabCloseResult fromA = await host.Closer.CloseToTheRightAsync(a, TestContext.CancellationToken);

		Assert.AreSequenceEqual([b, c], fromA.ClosedTabs);

		EditorTabCloseResult fromP = await host.Closer.CloseToTheRightAsync(p, TestContext.CancellationToken);

		Assert.AreSequenceEqual([a], fromP.ClosedTabs);
		Assert.AreEqual("p q", CloserTestHost.Names(host.Layout.ActiveGroup), "A pinned tab to the right of the tab stays open.");
	}

	[TestMethod]
	public async Task CloseSavedAsync_ClosesTheTabsWithNoUnsavedChanges()
	{
		using var host = new CloserTestHost();

		EditorTab p = host.Open("p");
		EditorTab dirty = host.Open("dirty", isDirty: true);
		EditorTab clean = host.Open("clean");

		host.Layout.Pin(p);

		EditorTabCloseResult result = await host.Closer.CloseSavedAsync(cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSame(clean, Assert.ContainsSingle(result.ClosedTabs));
		Assert.AreEqual("p dirty", CloserTestHost.Names(host.Layout.ActiveGroup));
		Assert.IsTrue(dirty.IsOpen);
		Assert.IsEmpty(host.Asked);
	}

	[TestMethod]
	public async Task CloseSavedAsync_WithAGroup_LeavesTheOtherGroupsAlone()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");
		EditorTab b = host.Open("b");
		EditorTab beside = host.Layout.Split(a, EditorSplitDirection.Right, tag: "a2");

		EditorTabCloseResult result = await host.Closer.CloseSavedAsync(a.Group, TestContext.CancellationToken);

		Assert.AreSequenceEqual([a, b], result.ClosedTabs);
		Assert.IsTrue(beside.IsOpen);
		Assert.AreSame(beside.Group, host.Layout.MainArea.Root);
	}

	[TestMethod]
	public async Task CloseAllAsync_ClosesTheUnpinnedTabsOfTheGroup()
	{
		using var host = new CloserTestHost();

		EditorTab p = host.Open("p");
		EditorTab a = host.Open("a");
		EditorTab b = host.Open("b");

		host.Layout.Pin(p);

		EditorTabCloseResult result = await host.Closer.CloseAllAsync(host.Layout.ActiveGroup, cancellationToken: TestContext.CancellationToken);

		Assert.AreSequenceEqual([a, b], result.ClosedTabs);
		Assert.AreSame(p, host.Layout.ActiveTab);
	}

	[TestMethod]
	public async Task CloseAllAsync_WithIncludePinned_ClosesThePinnedTabsToo()
	{
		using var host = new CloserTestHost();

		EditorTab p = host.Open("p");

		host.Layout.Pin(p);

		EditorTabCloseResult result = await host.Closer.CloseAllAsync(includePinned: true, cancellationToken: TestContext.CancellationToken);

		Assert.AreSame(p, Assert.ContainsSingle(result.ClosedTabs));
		Assert.IsNull(host.Layout.ActiveTab);
	}

	[TestMethod]
	public async Task CloseAllAsync_WithNoGroup_ClosesEveryGroupAndLeavesOneEmptyGroup()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");
		EditorTab beside = host.Layout.Split(a, EditorSplitDirection.Down, tag: "a2");

		EditorTabCloseResult result = await host.Closer.CloseAllAsync(cancellationToken: TestContext.CancellationToken);

		Assert.HasCount(2, result.ClosedTabs);
		Assert.IsFalse(beside.IsOpen);
		Assert.IsEmpty(Assert.ContainsSingle(host.Layout.Groups).Tabs);
	}

	[TestMethod]
	public async Task ARefusal_StopsTheCloseAtThatTab_AndKeepsTheTabsAfterIt()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");
		EditorTab dirty = host.Open("dirty", isDirty: true);
		EditorTab c = host.Open("c");

		host.Decision = EditorTabCloseDecision.Keep;

		EditorTabCloseResult result = await host.Closer.CloseAllAsync(cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(EditorTabCloseOutcome.Declined, result.Outcome);
		Assert.AreSame(dirty, result.DeclinedTab);
		Assert.AreSame(a, Assert.ContainsSingle(result.ClosedTabs));
		Assert.IsTrue(dirty.IsOpen);
		Assert.IsTrue(c.IsOpen);
	}

	[TestMethod]
	public async Task TheHost_IsAskedOnceForTheLastTabOfADocumentThatSeveralGroupsShow()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a", isDirty: true);

		host.Layout.Split(a, EditorSplitDirection.Right, tag: "a2");
		host.Layout.Split(a, EditorSplitDirection.Down, tag: "a3");

		EditorTabCloseResult result = await host.Closer.CloseAllAsync(cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.HasCount(3, result.ClosedTabs);
		Assert.HasCount(1, host.Asked);
	}

	[TestMethod]
	public async Task TheHost_IsCalledOnTheDispatcher_AndAnAwaitedAnswerNeverBlocksIt()
	{
		using var host = new CloserTestHost { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = host.Open("a", isDirty: true);

		Task<EditorTabCloseResult> closing = host.Closer.CloseAsync(a, TestContext.CancellationToken);

		Assert.IsFalse(closing.IsCompleted);
		Assert.IsTrue(a.IsOpen);

		host.Answer.SetResult(EditorTabCloseDecision.Close);

		Assert.IsTrue((await closing).Succeeded);
		Assert.IsFalse(a.IsOpen);
	}

	[TestMethod]
	public async Task Operations_RunOneAfterAnother_SoTheHostIsNeverAskedTwiceAtOnce()
	{
		using var host = new CloserTestHost { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = host.Open("a", isDirty: true);
		EditorTab b = host.Open("b", isDirty: true);

		Task<EditorTabCloseResult> first = host.Closer.CloseAsync(a, TestContext.CancellationToken);
		Task<EditorTabCloseResult> second = host.Closer.CloseAsync(b, TestContext.CancellationToken);

		Assert.AreSame(a, Assert.ContainsSingle(host.Asked));

		host.Answer.SetResult(EditorTabCloseDecision.Close);

		Assert.IsTrue((await first).Succeeded);
		Assert.IsTrue((await second).Succeeded);
		Assert.AreSequenceEqual([a, b], host.Asked);
	}

	[TestMethod]
	public async Task ATabThatClosedWhileTheOperationWaited_IsSkipped()
	{
		using var host = new CloserTestHost { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = host.Open("a", isDirty: true);
		EditorTab b = host.Open("b");

		Task<EditorTabCloseResult> closing = host.Closer.CloseAllAsync(cancellationToken: TestContext.CancellationToken);

		host.Layout.Remove(b);
		host.Answer.SetResult(EditorTabCloseDecision.Close);

		EditorTabCloseResult result = await closing;

		Assert.AreSequenceEqual([a], result.ClosedTabs);
	}

	[TestMethod]
	public async Task ACanceledToken_ReportsCanceledAndClosesNothing()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");

		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		EditorTabCloseResult result = await host.Closer.CloseAsync(a, cancellation.Token);

		Assert.AreEqual(EditorTabCloseOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(result.ClosedTabs);
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public async Task ATokenCanceledWhileTheHostIsAsked_ReportsCanceledAndKeepsTheTab()
	{
		using var host = new CloserTestHost { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab clean = host.Open("clean");
		EditorTab dirty = host.Open("dirty", isDirty: true);

		using var cancellation = new CancellationTokenSource();

		Task<EditorTabCloseResult> closing = host.Closer.CloseAllAsync(cancellationToken: cancellation.Token);

		Assert.AreSame(dirty, Assert.ContainsSingle(host.Asked));

		await cancellation.CancelAsync();

		EditorTabCloseResult result = await closing;

		Assert.AreEqual(EditorTabCloseOutcome.Canceled, result.Outcome);
		Assert.AreSame(clean, Assert.ContainsSingle(result.ClosedTabs));
		Assert.IsTrue(dirty.IsOpen);
	}

	[TestMethod]
	public async Task ATokenCanceledByTheHostWhileItAnswersClose_KeepsTheTabAndReportsCanceled()
	{
		using var host = new CloserTestHost();

		EditorTab dirty = host.Open("dirty", isDirty: true);

		using var cancellation = new CancellationTokenSource();

		using var closer = new EditorTabCloser(
			host.Layout,
			isDirty: host.IsDirty,

			confirmCloseAsync: (_, _) =>
			{
				cancellation.Cancel();
				return Task.FromResult(EditorTabCloseDecision.Close);
			},

			host.Dispatcher
		);

		EditorTabCloseResult result = await closer.CloseAsync(dirty, cancellation.Token);

		Assert.AreEqual(EditorTabCloseOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(result.ClosedTabs);
		Assert.IsTrue(dirty.IsOpen);
	}

	[TestMethod]
	public async Task ACloseThatWaitsBehindAnother_ReportsCanceledWhenItsTokenIsCanceled()
	{
		using var host = new CloserTestHost { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = host.Open("a", isDirty: true);
		EditorTab b = host.Open("b");

		using var cancellation = new CancellationTokenSource();

		Task<EditorTabCloseResult> first = host.Closer.CloseAsync(a, TestContext.CancellationToken);
		Task<EditorTabCloseResult> waiting = host.Closer.CloseAsync(b, cancellation.Token);

		await cancellation.CancelAsync();

		Assert.AreEqual(EditorTabCloseOutcome.Canceled, (await waiting).Outcome);
		Assert.IsTrue(b.IsOpen);

		host.Answer.SetResult(EditorTabCloseDecision.Close);

		Assert.IsTrue((await first).Succeeded);
	}

	[TestMethod]
	public async Task Dispose_EndsTheRunningOperationAsCanceled_AndRefusesTheNext()
	{
		using var host = new CloserTestHost { Answer = new TaskCompletionSource<EditorTabCloseDecision>() };

		EditorTab a = host.Open("a", isDirty: true);
		EditorTab b = host.Open("b");

		Task<EditorTabCloseResult> closing = host.Closer.CloseAsync(a, TestContext.CancellationToken);
		Task<EditorTabCloseResult> waiting = host.Closer.CloseAsync(b, TestContext.CancellationToken);

		host.Closer.Dispose();

		Assert.AreEqual(EditorTabCloseOutcome.Canceled, (await waiting).Outcome);

		host.Answer.SetResult(EditorTabCloseDecision.Close);

		Assert.AreEqual(EditorTabCloseOutcome.Canceled, (await closing).Outcome);
		Assert.IsTrue(a.IsOpen);
		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => host.Closer.CloseAsync(b, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task AFaultOfTheHost_ReachesTheCaller_AndTheNextOperationRuns()
	{
		using var host = new CloserTestHost { Fault = new InvalidOperationException("The question failed.") };

		EditorTab a = host.Open("a", isDirty: true);
		EditorTab b = host.Open("b");

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => host.Closer.CloseAsync(a, TestContext.CancellationToken));

		Assert.IsTrue(a.IsOpen);
		Assert.IsTrue((await host.Closer.CloseAsync(b, TestContext.CancellationToken)).Succeeded);
	}

	[TestMethod]
	public async Task NullArguments_Throw()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");

		Assert.ThrowsExactly<ArgumentNullException>(() => host.Closer.CloseAsync((EditorTab)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => host.Closer.CloseAsync((IReadOnlyList<EditorTab>)null!));
		Assert.ThrowsExactly<ArgumentException>(() => host.Closer.CloseAsync([a, null!]));
		Assert.ThrowsExactly<ArgumentNullException>(() => host.Closer.CloseAreaAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => host.Closer.CloseOthersAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => host.Closer.CloseToTheRightAsync(null!));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new EditorTabCloser(layout: null!, isDirty: host.IsDirty, confirmCloseAsync: CloserTestHost.NeverAsked, dispatcher: host.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new EditorTabCloser(layout: host.Layout, isDirty: null!, confirmCloseAsync: CloserTestHost.NeverAsked, dispatcher: host.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new EditorTabCloser(layout: host.Layout, isDirty: host.IsDirty, confirmCloseAsync: null!, dispatcher: host.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new EditorTabCloser(layout: host.Layout, isDirty: host.IsDirty, confirmCloseAsync: CloserTestHost.NeverAsked, dispatcher: null!)
		);

		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_ASetOfTabs_AsksOncePerUnsavedDocumentInTheOrderGiven()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a", isDirty: true);
		EditorTab b = host.Open("b", isDirty: true);
		EditorTab clean = host.Open("clean");
		EditorTab a2 = host.Layout.Split(a, EditorSplitDirection.Right, tag: "a2");

		EditorTabCloseResult result = await host.Closer.CloseAsync([b, a, clean, a2], TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual([b, a, clean, a2], result.ClosedTabs);
		Assert.AreSequenceEqual([b, a2], host.Asked, "The tab that goes last carries a document away, so only it is asked about.");
		Assert.IsFalse(a.IsOpen);
		Assert.IsFalse(a2.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_ASetOfTabs_StopsAtTheTabThatTheHostKeeps()
	{
		using var host = new CloserTestHost { Decision = EditorTabCloseDecision.Keep };

		EditorTab a = host.Open("a");
		EditorTab b = host.Open("b", isDirty: true);
		EditorTab c = host.Open("c", isDirty: true);

		EditorTabCloseResult result = await host.Closer.CloseAsync([a, b, c], TestContext.CancellationToken);

		Assert.AreEqual(EditorTabCloseOutcome.Declined, result.Outcome);
		Assert.AreSame(b, result.DeclinedTab);
		Assert.AreSame(a, Assert.ContainsSingle(result.ClosedTabs));
		Assert.AreSame(b, Assert.ContainsSingle(host.Asked), "The tabs after the declined one are not asked about.");
		Assert.IsTrue(b.IsOpen);
		Assert.IsTrue(c.IsOpen);
	}

	[TestMethod]
	public async Task CloseAsync_AnEmptySetOrClosedTabs_ClosesNothing()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");

		host.Layout.Remove(a);

		Assert.IsEmpty((await host.Closer.CloseAsync([], TestContext.CancellationToken)).ClosedTabs);

		EditorTabCloseResult result = await host.Closer.CloseAsync([a], TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsEmpty(result.ClosedTabs);
	}

	[TestMethod]
	public async Task CloseAreaAsync_ClosesEveryTabOfAFloatingAreaAndTheAreaLeaves()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");
		EditorTab b = host.Open("b", isDirty: true);
		EditorTab c = host.Open("c", isDirty: true);

		EditorArea area = host.Layout.Float(b);

		host.Layout.Move(c, (EditorGroup)area.Root);

		EditorGroup beside = host.Layout.Split(tab: c, direction: EditorSplitDirection.Right, tag: "beside", documentUri: c.DocumentUri).Group!;

		Assert.AreSame(area, beside.Area);

		EditorTabCloseResult result = await host.Closer.CloseAreaAsync(area, cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.HasCount(3, result.ClosedTabs);
		Assert.IsEmpty(host.Layout.FloatingAreas);
		Assert.AreSame(a, Assert.ContainsSingle(host.Layout.Groups.SelectMany(group => group.Tabs)));
		Assert.AreEqual(2, host.Asked.Count, "One question for each unsaved document.");
	}

	[TestMethod]
	public async Task CloseAreaAsync_AnAreaThatLeftTheLayout_ClosesNothingInTheAreaItsGroupMovedTo()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");
		EditorTab b = host.Open("b");

		host.Layout.Pin(b);

		EditorArea area = host.Layout.Float(b);
		var floated = (EditorGroup)area.Root;

		host.Layout.MoveGroup(floated, a.Group!, EditorSplitDirection.Right);

		Assert.IsEmpty(host.Layout.FloatingAreas);
		Assert.IsEmpty(area.Groups);

		EditorTabCloseResult result = await host.Closer.CloseAreaAsync(area, includePinned: true, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsEmpty(result.ClosedTabs);
		Assert.IsTrue(a.IsOpen);
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	public async Task CloseAreaAsync_AnAreaOfAnotherLayout_ClosesNothing()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");
		EditorTab b = host.Open("b");

		var other = new EditorLayout();

		EditorTab foreign = other.Open(a.DocumentUri, tag: "foreign");
		EditorArea area = other.MainArea;

		EditorTabCloseResult result = await host.Closer.CloseAreaAsync(area, includePinned: true, TestContext.CancellationToken);

		Assert.IsTrue(result.Succeeded);
		Assert.IsEmpty(result.ClosedTabs);
		Assert.IsTrue(foreign.IsOpen);
		Assert.IsTrue(a.IsOpen);
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	public async Task CloseAreaAsync_KeepsThePinnedTabsUnlessAskedToCloseThem()
	{
		using var host = new CloserTestHost();

		EditorTab a = host.Open("a");
		EditorTab b = host.Open("b");
		EditorTab c = host.Open("c");

		host.Layout.Pin(c);

		EditorArea area = host.Layout.Float(b);

		host.Layout.Move(c, (EditorGroup)area.Root);

		EditorTabCloseResult kept = await host.Closer.CloseAreaAsync(area, cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(kept.Succeeded);
		Assert.AreSame(b, Assert.ContainsSingle(kept.ClosedTabs));
		Assert.AreSame(area, Assert.ContainsSingle(host.Layout.FloatingAreas));
		Assert.IsTrue(c.IsOpen);

		EditorTabCloseResult all = await host.Closer.CloseAreaAsync(area, includePinned: true, TestContext.CancellationToken);

		Assert.AreSame(c, Assert.ContainsSingle(all.ClosedTabs));
		Assert.IsEmpty(host.Layout.FloatingAreas);
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public async Task CloseAreaAsync_StopsWhenTheHostKeepsAnUnsavedDocument()
	{
		using var host = new CloserTestHost { Decision = EditorTabCloseDecision.Keep };

		EditorTab a = host.Open("a");
		EditorTab b = host.Open("b", isDirty: true);
		EditorTab c = host.Open("c");

		EditorArea area = host.Layout.Float(b);

		host.Layout.Move(c, (EditorGroup)area.Root);

		EditorTabCloseResult result = await host.Closer.CloseAreaAsync(area, cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(EditorTabCloseOutcome.Declined, result.Outcome);
		Assert.AreSame(b, result.DeclinedTab);
		Assert.IsEmpty(result.ClosedTabs);
		Assert.AreSame(area, Assert.ContainsSingle(host.Layout.FloatingAreas));
		Assert.IsTrue(c.IsOpen);
		Assert.IsTrue(a.IsOpen);
	}

	// A layout over documents that stand in for open files; a document is unsaved while the test host lists it.
	private sealed class CloserTestHost : IDisposable
	{
		private readonly HashSet<DocumentUri> _dirty = [];

		private int _documentCount;

		public CloserTestHost()
		{
			Layout = new EditorLayout();
			Dispatcher = new FakeUiDispatcher();
			Closer = new EditorTabCloser(Layout, isDirty: IsDirty, confirmCloseAsync: AskAsync, Dispatcher);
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

		public bool IsDirty(DocumentUri documentUri)
		{
			Probed.Add(documentUri);

			return _dirty.Contains(documentUri);
		}

		public EditorTab Open(string name, bool isDirty = false)
		{
			DocumentUri documentUri = TestDocumentUris.Of($"document-{++_documentCount}");

			if (isDirty)
				_ = _dirty.Add(documentUri);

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
