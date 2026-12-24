namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>In which order the calls get a history that a run uses, and which of them do not wait for it.</summary>
[TestClass]
public sealed class UndoRunOrderTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	private readonly UndoTestHost _host = new();
	private readonly GatedUndoEntry _busy = new("busy");

	public TestContext TestContext { get; set; } = null!;

	private CancellationToken Token => TestContext.CancellationToken;

	private UndoHistory Level => _host.Level;

	private UndoHistory Tree => _host.Tree;

	// The level is older than the tree and the third history is newer. The run in the tree could wait for the level at the same moment.
	[TestMethod]
	public async Task ACallFromARunThatHoldsANewerHistoryToo_DoesNotWaitForTheOneInBetween()
	{
		UndoHistory newest = _host.Tracker.CreateHistory("newest");
		Task<UndoResult> run = await KeepBusyAsync(Tree);
		UndoResult? inner = null;

		async ValueTask UndoTreeAsync(CancellationToken cancellationToken) =>
			inner = await Tree.UndoAsync(cancellationToken).AsTask().WaitAsync(s_timeout, cancellationToken);

		_host.Tracker.RecordSpanning(Entry("spanning", UndoTreeAsync), [Level, newest]);

		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Refused, inner?.Outcome);

		_busy.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
	}

	[TestMethod]
	public async Task ACallFromARun_WaitsForABusyNewerHistory_AlthoughItsStepSpansAFreeOlderOne()
	{
		UndoHistory middle = _host.Tracker.CreateHistory("middle");
		UndoHistory newest = _host.Tracker.CreateHistory("newest");

		_host.Tracker.RecordSpanning(Entry("spanning"), [Level, middle, newest]);
		Task<UndoResult> run = await KeepBusyAsync(newest);

		(Task<UndoResult> outer, Task<UndoResult>[] inner) = await CallFromARunAsync(Tree, () => [middle.UndoAsync(Token).AsTask()]);
		Assert.IsFalse(inner[0].IsCompleted);

		_busy.ReleaseUndo();
		await Task.WhenAll(run, outer).WaitAsync(s_timeout, Token);

		UndoResult result = await inner[0];
		Assert.AreEqual((UndoOutcome.Applied, "spanning"), (result.Outcome, result.Description));
	}

	// The step of the first call spans a busy history, and that of the second one lies in the free tree alone.
	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task ACall_WaitsBehindAnEarlierOneOnTheSameHistory_ThatWaitsForAnotherHistory(bool isFromTheSameRun)
	{
		UndoHistory newest = _host.Tracker.CreateHistory("newest");

		_host.Tracker.RecordSpanning(Entry("spanning"), [Tree, newest]);
		Tree.Record(Entry("undone", author: "bob"));
		_ = await Tree.ForAuthor("bob").UndoAsync(Token);

		Task<UndoResult> run = await KeepBusyAsync(newest);
		Func<Task<UndoResult>> redo = () => Tree.RedoAsync(Token).AsTask();

		(Task<UndoResult> outer, Task<UndoResult>[] inner) = await CallFromARunAsync(
			Level,
			() => isFromTheSameRun ? [Tree.UndoAsync(Token).AsTask(), redo()] : [Tree.UndoAsync(Token).AsTask()]
		);

		Task<UndoResult> second = isFromTheSameRun ? inner[1] : _host.InOwnFlow(redo);
		Assert.IsFalse(second.IsCompleted, "It would run at once if it passed the first one.");

		_busy.ReleaseUndo();
		await Task.WhenAll(run, outer, second).WaitAsync(s_timeout, Token);

		Assert.AreEqual((UndoOutcome.Applied, "spanning"), ((await inner[0]).Outcome, (await inner[0]).Description));
		Assert.AreEqual("spanning", (await second).Description, "The first call undid it, so it is the next one to be done again.");
	}

	[TestMethod]
	public async Task ARunInsideARun_MayTakeThePlacesOfTheOuterOne()
	{
		bool isTaken = false;

		Tree.Record(
			Entry(
				"inner",
				_ =>
				{
					isTaken = Level.TryBeginGroup("work", UndoPlaces.Of("r1"), out UndoGroup? group, out UndoStep? _);
					group?.Dispose();

					return ValueTask.CompletedTask;
				}
			)
		);

		Level.Record(Entry("outer", async token => _ = await Tree.UndoAsync(token)));

		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(Token)).Outcome);
		Assert.IsTrue(isTaken);
	}

	private static IUndoEntry Entry(string name, Func<CancellationToken, ValueTask>? undoAsync = null, string? author = null) =>
		UndoEntryFactory.Create(name, undoAsync ?? (_ => ValueTask.CompletedTask), _ => ValueTask.CompletedTask, UndoPlaces.Of("r1/a"), author);

	/// <summary>Starts an undo in a history that lasts until the gate of the entry opens.</summary>
	private async Task<Task<UndoResult>> KeepBusyAsync(UndoHistory history)
	{
		history.Record(_busy);
		Task<UndoResult> run = _host.InOwnFlow(() => history.UndoAsync(Token).AsTask());
		await _busy.UndoStarted.WaitAsync(s_timeout, Token);

		return run;
	}

	/// <summary>Makes calls inside the entry of an undo, which waits for them.</summary>
	private async Task<(Task<UndoResult> Outer, Task<UndoResult>[] Inner)> CallFromARunAsync(UndoHistory history, Func<Task<UndoResult>[]> call)
	{
		TaskCompletionSource<Task<UndoResult>[]> made = new(TaskCreationOptions.RunContinuationsAsynchronously);

		history.Record(
			Entry(
				"calling",
				async token =>
				{
					Task<UndoResult>[] calls = call();
					made.SetResult(calls);

					_ = await Task.WhenAll(calls).WaitAsync(token);
				}
			)
		);

		Task<UndoResult> outer = _host.InOwnFlow(() => history.UndoAsync(Token).AsTask());
		return (outer, await made.Task.WaitAsync(s_timeout, Token));
	}
}
