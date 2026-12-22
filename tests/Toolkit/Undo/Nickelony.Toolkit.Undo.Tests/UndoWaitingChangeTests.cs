namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers what other flows do while a run is in flight: the changes of the lists that wait for it, those that do not, and
/// the steps that leave under it.
/// </summary>
[TestClass]
public sealed class UndoWaitingChangeTests
{
	private readonly UndoTestHost _host = new();

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	// A save and a barrier count from their call.
	[TestMethod]
	public async Task ASaveDuringARun_DoesNotHoldWhatAnOpenGroupTookInAfterTheCall()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r2/a");
		UndoGroup group = _host.Open("batch", "linus");

		Level.MarkSaved();
		_ = _host.Write("linus", "r1/a", "1", group);

		running.ReleaseUndo();
		_ = await run;
		group.Dispose();

		Assert.IsTrue(Level.IsDirty, "The file was written before the change of the group.");

		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.IsFalse(Level.IsDirty);
	}

	[TestMethod]
	public async Task ASaveDuringARun_IsReachedAgainByTheUndoOfALaterRecord()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r2/a");

		Level.MarkSaved();
		_ = _host.Write("ada", "r1/a", "1");

		running.ReleaseUndo();
		_ = await run;

		Assert.IsTrue(Level.IsDirty);

		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.IsFalse(Level.IsDirty);
	}

	[TestMethod]
	public async Task ASaveInTheMiddleOfAGroupChange_ThatWaitsForARun_LosesThePoint()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r2/a");
		UndoGroup group = _host.Open("batch", "linus");
		IUndoEntry typing = _host.Write("linus", "r1/a", "1", group);

		Level.MarkSaved();
		Assert.IsTrue(Level.TryAmendNewest(typing, group));

		running.ReleaseUndo();
		_ = await run;
		group.Dispose();
		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.IsTrue(Level.IsDirty, "The file holds the first half of the change, which no step reaches.");
	}

	[TestMethod]
	public async Task ABarrierDuringARun_LeavesTheChangesThatBeganAfterTheCall()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r2/a");
		UndoGroup group = _host.Open("batch", "linus");
		_ = _host.Write("linus", "r1/b", "0", group);

		Level.RecordBarrier("permanent delete");

		_ = _host.Write("linus", "r1/b", "1", group);
		using UndoCaptureHandle<string[]> drag = _host.Capture("drag", "ada", "r1/a");

		running.ReleaseUndo();
		_ = await run;
		group.Dispose();
		_host.Set("r1/a", "2");
		_ = drag.Commit();

		Assert.AreEqual("drag | batch", UndoTestHost.Show(Level.UndoSteps));

		_ = await Level.UndoAsync(TestContext.CancellationToken);
		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("- 0 -", _host.Values, "The change before the barrier stays.");
	}

	[TestMethod]
	public async Task AClearThatWaits_StaysBehindARecordThatWaitsForAnotherHistory()
	{
		(GatedUndoEntry inLevel, ValueTask<UndoResult> levelRun) = await StartUndoAsync("r1/a");
		(GatedUndoEntry inTree, ValueTask<UndoResult> treeRun) = await StartUndoAsync("r1/a", _host.Tree);

		_host.Tracker.RecordSpanning(new RecordingUndoEntry("rename"), [Level, _host.Tree]);
		Level.Clear();

		inLevel.ReleaseUndo();
		_ = await levelRun;

		Assert.IsTrue(Level.CanRedo, "The clear waits behind the rename, which waits for the run on the tree.");

		inTree.ReleaseUndo();
		_ = await treeRun;

		Assert.IsEmpty(Level.UndoSteps);
		Assert.IsEmpty(Level.RedoSteps);
		Assert.IsFalse(_host.Tree.CanUndo);
	}

	// A step that runs leaves when its run ended.
	[TestMethod]
	public async Task AStepThatIsTakenAlongDuringItsRun_LeavesAfterTheRunAndIsDisposedOnlyThen()
	{
		GatedUndoCheck gate = new();
		RecordingUndoEntry running = new("running") { Places = UndoPlaces.Of("r1/a"), UndoCheck = gate.CheckAsync };
		UndoGroup group = _host.Open("rename", "grace");

		Level.Record(running);
		ValueTask<UndoResult> run = Level.UndoAsync(TestContext.CancellationToken);
		await gate.Started;

		DropOver("r1/a", group, Level);

		Assert.AreEqual(0, running.DisposeCount, "The run still uses the entry.");

		gate.Release();

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.AreEqual(1, running.DisposeCount);
		Assert.IsEmpty(Level.RedoSteps, "The step lies under a change that stays for good.");
	}

	[TestMethod]
	public async Task AGroupThatIsTakenAlongDuringItsRevert_KeepsItsEntriesUntilTheRevertEnds()
	{
		GatedUndoCheck gate = new();
		RecordingUndoEntry running = new("running") { Places = UndoPlaces.Of("r1/a"), UndoCheck = gate.CheckAsync };
		UndoGroup reverting = _host.Open("batch", "ada");
		UndoGroup group = _host.Open("rename", "grace");

		Level.Record(running, reverting);
		ValueTask<UndoResult> revert = reverting.RevertAsync(TestContext.CancellationToken);
		await gate.Started;

		DropOver("r1/a", group, Level);

		Assert.AreEqual(0, running.DisposeCount, "The revert still uses the entry.");

		gate.Release();

		Assert.AreEqual(UndoOutcome.Applied, (await revert).Outcome);
		Assert.AreEqual(1, running.DisposeCount);
	}

	[TestMethod]
	public async Task AGroupThatIsTakenAlongDuringARefusedRevert_LeavesNoStep()
	{
		GatedUndoCheck gate = new();
		RecordingUndoEntry running = new("running") { Places = UndoPlaces.Of("r1/a"), UndoCheck = gate.CheckAsync };
		UndoGroup reverting = _host.Open("batch", "ada");
		UndoGroup group = _host.Open("rename", "grace");

		Level.Record(running, reverting);
		ValueTask<UndoResult> revert = reverting.RevertAsync(TestContext.CancellationToken);
		await gate.Started;

		DropOver("r1/a", group, Level);
		gate.Release(UndoReadiness.Blocked("The file is open elsewhere."));

		Assert.AreEqual(UndoOutcome.Refused, (await revert).Outcome);
		Assert.IsEmpty(Level.UndoSteps, "The group lies under a change that stays for good.");
		Assert.AreEqual(1, running.DisposeCount);
	}

	[TestMethod]
	public async Task AStepThatIsTakenAlongWhileOnePartOfItRuns_LeavesTheOtherHistoriesToo()
	{
		GatedUndoCheck gate = new();
		UndoHistory text = _host.Tracker.CreateHistory("text");
		UndoGroup group = _host.Open("rename", "grace");

		using (_host.Tracker.BeginGroup("move", "ada"))
		{
			Level.Record(new RecordingUndoEntry("level") { Places = UndoPlaces.Of("r1/a"), UndoCheck = gate.CheckAsync });
			text.Record(new RecordingUndoEntry("text"));
		}

		ValueTask<UndoResult> run = Level.UndoHereOnlyAsync(Level.UndoSteps[0], TestContext.CancellationToken);
		await gate.Started;

		DropOver("r1/a", group, text);
		gate.Release();

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.IsEmpty(text.UndoSteps, "The part of the text lies under a change that stays for good.");
	}

	[TestMethod]
	public async Task TheByteBudget_LeavesAStepThatRuns_UntilTheNextRecord()
	{
		UndoHistory small = _host.Tracker.CreateHistory("small", new UndoHistoryOptions { MaxEstimatedBytes = 6 });
		GatedUndoCheck gate = new();

		small.Record(
			new RecordingUndoEntry("old") { Author = "ada", Places = UndoPlaces.Of("r2/a"), EstimatedBytes = 3, UndoCheck = gate.CheckAsync }
		);

		using UndoCaptureHandle<string[]> drag = Level.BeginCapture(
			_host.CreateRequest("drag", "ada", "r1/a") with { EstimateBytes = _ => 2 }
		);

		_host.Tracker.RecordSpanning(
			new RecordingUndoEntry("both") { Author = "grace", Places = UndoPlaces.Of("r1/a"), EstimatedBytes = 3 },
			[Level, small]
		);

		ValueTask<UndoResult> run = small.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);
		await gate.Started;

		// The drag joins the step of both histories, so the budget is over in the history whose oldest step runs.
		_host.Set("r1/a", "1");
		_ = await Task.Run(drag.Commit, TestContext.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

		gate.Release();

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.AreEqual("old", UndoTestHost.Show(small.RedoSteps));

		small.Record(new RecordingUndoEntry("next") { Author = "linus", Places = UndoPlaces.Of("r1/b"), EstimatedBytes = 1 });

		Assert.IsEmpty(small.RedoSteps);
		Assert.AreEqual("next | drag, both", UndoTestHost.Show(small.UndoSteps));
	}

	/// <summary>Records a step and starts its undo, which stays in flight until the test releases the entry.</summary>
	private async Task<(GatedUndoEntry Entry, ValueTask<UndoResult> Run)> StartUndoAsync(string place, UndoHistory? history = null)
	{
		GatedUndoEntry entry = new("running") { Places = UndoPlaces.Of(place) };
		(history ?? Level).Record(entry);

		ValueTask<UndoResult> run = (history ?? Level).UndoAsync(TestContext.CancellationToken);
		await entry.UndoStarted;

		return (entry, run);
	}

	/// <summary>
	/// Lets a group change a place in a history that a run holds and in the tree, where a barrier then keeps the change for
	/// good, so what lies under it in the history has to leave.
	/// </summary>
	private void DropOver(string place, UndoGroup group, UndoHistory history)
	{
		_host.Tracker.RecordSpanning(new RecordingUndoEntry("over") { Places = UndoPlaces.Of(place) }, [history, _host.Tree], group);
		_host.Tree.RecordBarrier("a permanent delete", UndoPlaces.Of(place));
	}
}
