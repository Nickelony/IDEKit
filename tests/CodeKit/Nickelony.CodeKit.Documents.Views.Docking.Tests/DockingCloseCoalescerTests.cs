using Nickelony.CodeKit.Documents.Views.Tabs;

namespace Nickelony.CodeKit.Documents.Views.Docking.Tests;

[TestClass]
public sealed class DockingCloseCoalescerTests
{
	[TestMethod]
	public async Task TheCancelsOfOneTurn_BecomeOneCloseOfTheirSet()
	{
		var layout = new EditorLayout();
		var dispatcher = new FakeQueuedDispatcher();
		var sets = new List<IReadOnlyList<EditorTab>>();

		var coalescer = new DockingCloseCoalescer(
			closeTabsAsync: tabs =>
			{
				sets.Add(tabs);
				return Task.FromResult(new EditorTabCloseResult(EditorTabCloseOutcome.Closed, tabs));
			},

			closeAreaAsync: _ => throw new InvalidOperationException("No area was asked for."),
			dispatcher
		);

		EditorTab a = layout.Open(DockingTestHost.Uri("a"));
		EditorTab b = layout.Open(DockingTestHost.Uri("b"));

		Task<EditorTabCloseResult> first = coalescer.CloseAsync(b);
		Task<EditorTabCloseResult> second = coalescer.CloseAsync(a);
		Task<EditorTabCloseResult> repeated = coalescer.CloseAsync(b);

		Assert.AreEqual(1, dispatcher.QueuedCount);
		Assert.IsEmpty(sets, "Nothing closes before the turn ends.");

		dispatcher.Pump();

		Assert.AreSame(first, second);
		Assert.AreSame(first, repeated);
		Assert.AreSequenceEqual(new[] { b, a }, Assert.ContainsSingle(sets));
		Assert.IsTrue((await first).Succeeded);
	}

	[TestMethod]
	public async Task TheWindowOfOneArea_ClosesByAreaAndAKeptDocumentEndsTheBatch()
	{
		var layout = new EditorLayout();
		var dispatcher = new FakeQueuedDispatcher();
		var areas = new List<EditorArea>();

		EditorTab a = layout.Open(DockingTestHost.Uri("a"));
		EditorTab b = layout.Open(DockingTestHost.Uri("b"));

		EditorArea area = layout.Float(b);

		var coalescer = new DockingCloseCoalescer(
			closeTabsAsync: _ => throw new InvalidOperationException("No set of tabs was asked for."),

			closeAreaAsync: requested =>
			{
				areas.Add(requested);
				return Task.FromResult(new EditorTabCloseResult(EditorTabCloseOutcome.Declined, [], b));
			},

			dispatcher
		);

		Task<EditorTabCloseResult> closing = coalescer.CloseAsync(area);

		dispatcher.Pump();

		EditorTabCloseResult result = await closing;

		Assert.AreSame(area, Assert.ContainsSingle(areas));
		Assert.AreEqual(EditorTabCloseOutcome.Declined, result.Outcome);
		Assert.AreSame(b, result.DeclinedTab);
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public async Task AnAreaTogetherWithATab_ClosesAsOneSetWithoutRepeats()
	{
		var layout = new EditorLayout();
		var dispatcher = new FakeQueuedDispatcher();
		var sets = new List<IReadOnlyList<EditorTab>>();

		var coalescer = new DockingCloseCoalescer(
			closeTabsAsync: tabs =>
			{
				sets.Add(tabs);
				return Task.FromResult(new EditorTabCloseResult(EditorTabCloseOutcome.Closed, tabs));
			},

			closeAreaAsync: _ => throw new InvalidOperationException("The set holds more than the area."),
			dispatcher
		);

		EditorTab a = layout.Open(DockingTestHost.Uri("a"));
		EditorTab b = layout.Open(DockingTestHost.Uri("b"));
		EditorTab c = layout.Open(DockingTestHost.Uri("c"));

		EditorArea area = layout.Float(c);

		_ = coalescer.CloseAsync(b);
		_ = coalescer.CloseAsync(area);

		Task<EditorTabCloseResult> closing = coalescer.CloseAsync(c);

		dispatcher.Pump();

		Assert.IsTrue((await closing).Succeeded);
		Assert.AreSequenceEqual(new[] { b, c }, Assert.ContainsSingle(sets));
		Assert.IsNotNull(a);
	}

	[TestMethod]
	public async Task AnAreaThatLeftTheLayoutBeforeTheTurnEnds_AddsNoTabToTheSet()
	{
		var layout = new EditorLayout();
		var dispatcher = new FakeQueuedDispatcher();
		var sets = new List<IReadOnlyList<EditorTab>>();

		var coalescer = new DockingCloseCoalescer(
			closeTabsAsync: tabs =>
			{
				sets.Add(tabs);
				return Task.FromResult(new EditorTabCloseResult(EditorTabCloseOutcome.Closed, tabs));
			},

			closeAreaAsync: _ => throw new InvalidOperationException("The set holds more than the area."),
			dispatcher
		);

		EditorTab a = layout.Open(DockingTestHost.Uri("a"));
		EditorTab b = layout.Open(DockingTestHost.Uri("b"));
		EditorTab c = layout.Open(DockingTestHost.Uri("c"));

		EditorArea area = layout.Float(c);

		_ = coalescer.CloseAsync(area);

		Task<EditorTabCloseResult> closing = coalescer.CloseAsync(b);

		layout.MoveGroup((EditorGroup)area.Root, a.Group!, EditorSplitKind.Right);
		dispatcher.Pump();

		Assert.IsTrue((await closing).Succeeded);
		Assert.AreSame(b, Assert.ContainsSingle(Assert.ContainsSingle(sets)), "The tab of the group that moved on stays open.");
		Assert.IsTrue(c.IsOpen);
	}

	[TestMethod]
	public async Task AFaultOfTheCloser_ReachesTheTask_AndTheNextTurnStartsANewBatch()
	{
		var layout = new EditorLayout();
		var dispatcher = new FakeQueuedDispatcher();

		int calls = 0;

		var coalescer = new DockingCloseCoalescer(
			closeTabsAsync: tabs =>
			{
				calls++;

				return calls == 1
					? throw new InvalidOperationException("The question failed.")
					: Task.FromResult(new EditorTabCloseResult(EditorTabCloseOutcome.Closed, tabs));
			},

			closeAreaAsync: _ => throw new InvalidOperationException("No area was asked for."),
			dispatcher
		);

		EditorTab a = layout.Open(DockingTestHost.Uri("a"));

		Task<EditorTabCloseResult> failed = coalescer.CloseAsync(a);

		dispatcher.Pump();

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => failed);

		Task<EditorTabCloseResult> again = coalescer.CloseAsync(a);

		dispatcher.Pump();

		Assert.AreNotSame(failed, again);
		Assert.IsTrue((await again).Succeeded);
	}

	[TestMethod]
	public void NullArguments_Throw()
	{
		var layout = new EditorLayout();
		var dispatcher = new FakeQueuedDispatcher();

		var coalescer = new DockingCloseCoalescer(
			closeTabsAsync: tabs => Task.FromResult(new EditorTabCloseResult(EditorTabCloseOutcome.Closed, tabs)),
			closeAreaAsync: _ => Task.FromResult(new EditorTabCloseResult(EditorTabCloseOutcome.Closed, [])),
			dispatcher
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => coalescer.CloseAsync((EditorTab)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => coalescer.CloseAsync((EditorArea)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DockingCloseCoalescer((EditorTabCloser)null!, dispatcher));
		Assert.IsNotNull(layout);
	}
}
