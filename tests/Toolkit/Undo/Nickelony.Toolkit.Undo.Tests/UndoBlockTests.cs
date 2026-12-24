namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers <see cref="UndoHistory.BlockUndo"/>: what a window that works on the document holds back, what goes on beside it,
/// and when it ends.
/// </summary>
[TestClass]
public sealed class UndoBlockTests
{
	private readonly UndoTestHost _host = new();

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	private CancellationToken Token => TestContext.CancellationToken;

	[TestMethod]
	public async Task AnUndoAndARedo_AreRefusedAtThePlacesOfTheBlock_UntilItEnds()
	{
		_ = _host.Write(author: null, "r1/a", "1");
		_ = _host.Write(author: null, "r1/a", "2");
		_ = await Level.UndoAsync(Token);

		using (Level.BlockUndo("Edit trigger", UndoPlaces.Of("r1")))
		{
			UndoResult undo = await Level.UndoAsync(Token);

			Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
			Assert.AreEqual("'Edit trigger' is still going on, so '1' cannot be undone yet.", undo.Message);
			Assert.IsFalse(undo.IsPermanent);
			Assert.AreSame(Level.NextUndo, undo.Step);
			Assert.AreEqual("Edit trigger", undo.BlockingStep?.Description);
			Assert.IsTrue(undo.BlockingStep?.IsInProgress);
			Assert.AreEqual("r1", undo.BlockingStep?.Places.ToString());
			Assert.AreSequenceEqual([null], undo.BlockingStep?.Authors ?? []);

			UndoResult redo = await Level.RedoAsync(Token);

			Assert.AreEqual(UndoOutcome.Refused, redo.Outcome);
			Assert.AreEqual("'Edit trigger' is still going on, so '2' cannot be redone yet.", redo.Message);
		}

		Assert.AreEqual(UndoOutcome.Applied, (await Level.RedoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(Token)).Outcome);
	}

	/// <summary>A menu that is enabled while each call is refused would lie for as long as the window is open.</summary>
	[TestMethod]
	public async Task CanUndoAndNextUndo_TellTheSameAsTheCall()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("ada", "r1/a", "2");
		_ = await Level.UndoAsync(Token);

		IDisposable block = Level.BlockUndo("Edit trigger");

		Assert.IsFalse(Level.CanUndo);
		Assert.IsFalse(Level.CanRedo);
		Assert.IsFalse(Level.ForAuthor("ada").CanUndo);
		Assert.IsFalse(Level.ForAuthor("ada").CanRedo);
		Assert.AreEqual("1", Level.NextUndo?.Description);
		Assert.AreEqual("Edit trigger", Level.NextUndo?.FindBlockingStep()?.Description);
		Assert.AreEqual("Edit trigger", Level.NextRedo?.FindBlockingStep()?.Description);

		block.Dispose();

		Assert.IsTrue(Level.CanUndo);
		Assert.IsTrue(Level.CanRedo);
		Assert.IsNull(Level.NextUndo?.FindBlockingStep());
	}

	[TestMethod]
	public async Task AStepAtAnotherPlace_RunsBesideTheBlock()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("grace", "r2/a", "2");

		using IDisposable block = Level.BlockUndo("Edit trigger", UndoPlaces.Of("r1"));

		Assert.IsTrue(Level.CanUndo);
		Assert.IsFalse(Level.ForAuthor("ada").CanUndo);
		Assert.AreEqual(UndoOutcome.Applied, (await Level.ForAuthor("grace").UndoAsync(Token)).Outcome);
		Assert.IsFalse(Level.CanUndo);
	}

	/// <summary>To undo the newer step first would not help, so the answer does not send anybody there.</summary>
	[TestMethod]
	public async Task TheBlock_IsNamedBeforeAStepInTheWay()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("grace", place: null, "2");

		using IDisposable block = Level.BlockUndo("Edit trigger", UndoPlaces.Of("r1"));

		Assert.AreEqual("Edit trigger", (await Level.ForAuthor("ada").UndoAsync(Token)).BlockingStep?.Description);
	}

	[TestMethod]
	public async Task ARevert_IsRefusedToo_AndTheGroupCommits()
	{
		UndoGroup group = _host.Open("batch", "agent");
		_ = _host.Write("agent", "r1/a", "1", group);

		IDisposable block = Level.BlockUndo("Edit trigger");
		UndoResult result = await group.RevertAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("Edit trigger", result.BlockingStep?.Description);
		Assert.AreEqual(
			"'Edit trigger' is still going on, so 'batch' cannot be undone yet. Nothing was taken back, and the group commits as its disposal would.",
			result.Message
		);

		block.Dispose();
		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(Token)).Outcome);
	}

	[TestMethod]
	public void EverythingElse_GoesOnBesideTheBlock()
	{
		_ = _host.Write(author: null, "r1/a", "1");
		Level.MarkSaved();

		using (Level.BlockUndo("Edit trigger"))
		{
			Assert.IsFalse(Level.IsDirty);
			Assert.AreEqual("1", UndoTestHost.Show(Level.UndoSteps));

			Assert.IsTrue(Level.TryBeginGroup("group", UndoPlaces.Everything, out UndoGroup? group, out _));
			_ = _host.Write(author: null, "r1/a", "2", group);
			group.Dispose();

			int value = 0;

			Assert.IsTrue(
				Level.TryBeginCapture(
					new UndoCaptureRequest<int> { Description = "capture", CaptureState = () => value, ApplyState = state => value = state },
					out UndoCaptureHandle<int>? capture,
					out _
				)
			);

			value = 1;
			Assert.AreEqual(UndoCaptureOutcome.Recorded, capture.Commit());

			Assert.IsTrue(Level.TryBeginSave("save", out UndoSaveHandle? save, out _));
			save.EndReading();
			save.Complete();

			Assert.IsFalse(Level.IsDirty);
			Assert.AreEqual("capture | group | 1", UndoTestHost.Show(Level.UndoSteps));
		}

		Assert.IsFalse(Level.IsDirty);
		Assert.AreEqual("capture | group | 1", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public async Task TheBeginAndTheEnd_RaiseChanged_AlsoOfAHistoryThatSharesAStep()
	{
		UndoHistory other = _host.Tracker.CreateHistory("other");
		_host.Tracker.RecordSpanning(new RecordingUndoEntry("shared"), [Level, _host.Tree]);

		Dictionary<UndoHistory, int> changes = new() { [Level] = 0, [_host.Tree] = 0, [other] = 0 };

		foreach (UndoHistory history in changes.Keys.ToArray())
			history.Changed += (_, _) => changes[history]++;

		IDisposable block = Level.BlockUndo("Edit trigger");

		Assert.AreSequenceEqual([1, 1, 0], changes.Values);
		Assert.IsFalse(_host.Tree.CanUndo);
		Assert.AreEqual("'Edit trigger' in another history is still going on, so 'shared' cannot be undone yet.", (await _host.Tree.UndoAsync(Token)).Message);

		block.Dispose();
		block.Dispose();

		Assert.AreSequenceEqual([2, 2, 0], changes.Values);
		Assert.IsTrue(_host.Tree.CanUndo);
	}

	[TestMethod]
	public async Task TwoBlocks_HoldThePlaceUntilBothEnded_AndASecondDisposalEndsNeither()
	{
		_ = _host.Write(author: null, "r1/a", "1");

		IDisposable first = Level.BlockUndo("Edit trigger", UndoPlaces.Of("r1"));
		IDisposable second = Level.BlockUndo("Edit trigger", UndoPlaces.Of("r1"));

		first.Dispose();
		first.Dispose();

		Assert.AreEqual(UndoOutcome.Refused, (await Level.UndoAsync(Token)).Outcome);
		Assert.IsFalse(Level.CanUndo);

		second.Dispose();
		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(Token)).Outcome);
	}

	[TestMethod]
	public async Task ACallThatWasMadeBeforeTheBlock_EndsAsIfThereWereNone()
	{
		TaskCompletionSource check = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource undo = new(TaskCreationOptions.RunContinuationsAsynchronously);

		Level.Record(new RecordingUndoEntry("waits for its turn"));
		Level.Record(UndoEntryFactory.Create("runs", async _ => await undo.Task, _ => ValueTask.CompletedTask));
		_host.Tree.Record(new WaitingEntry(check.Task));

		Task<UndoResult> running = Level.UndoAsync(Token).AsTask();
		Task<UndoResult> waiting = Level.UndoAsync(Token).AsTask();
		Task<UndoResult> checking = _host.Tree.UndoAsync(Token).AsTask();

		using IDisposable block = Level.BlockUndo("Edit trigger");
		using IDisposable blockOfTree = _host.Tree.BlockUndo("Edit trigger");

		undo.SetResult();
		check.SetResult();

		Assert.AreEqual(UndoOutcome.Applied, (await running).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await waiting).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await checking).Outcome);
		Assert.AreEqual(UndoOutcome.Refused, (await Level.RedoAsync(Token)).Outcome, "A call that comes now meets the block.");
	}

	[TestMethod]
	[DataRow(true, UndoOutcome.Applied)]
	[DataRow(false, UndoOutcome.Refused)]
	public async Task ACallThatWaitsForItsTurn_AsksWhetherTheBlockIsStillThere(bool ends, UndoOutcome expected)
	{
		TaskCompletionSource undo = new(TaskCreationOptions.RunContinuationsAsynchronously);

		Level.Record(new RecordingUndoEntry("waits for its turn"));
		Level.Record(UndoEntryFactory.Create("runs", async _ => await undo.Task, _ => ValueTask.CompletedTask));

		Task<UndoResult> running = Level.UndoAsync(Token).AsTask();
		using IDisposable block = Level.BlockUndo("Edit trigger");
		Task<UndoResult> waiting = Level.UndoAsync(Token).AsTask();

		if (ends)
			block.Dispose();

		undo.SetResult();

		Assert.AreEqual(UndoOutcome.Applied, (await running).Outcome);
		Assert.AreEqual(expected, (await waiting).Outcome);
	}

	/// <summary>The entry of a step can undo in another history, and half a step would be left when that is refused.</summary>
	[TestMethod]
	public async Task ACallFromInsideARunThatBeganBeforeTheBlock_GoesOnAsTheRunDoes()
	{
		TaskCompletionSource undo = new(TaskCreationOptions.RunContinuationsAsynchronously);
		UndoResult? inner = null;

		_host.Tree.Record(new RecordingUndoEntry("inner"));

		Level.Record(UndoEntryFactory.Create(
			"outer",
			async _ =>
			{
				await undo.Task;
				inner = await _host.Tree.UndoAsync(Token);
			},
			_ => ValueTask.CompletedTask
		));

		Task<UndoResult> running = Level.UndoAsync(Token).AsTask();
		using IDisposable block = _host.Tree.BlockUndo("Edit trigger");

		undo.SetResult();
		_ = await running;

		Assert.AreEqual(UndoOutcome.Applied, inner?.Outcome);
	}

	[TestMethod]
	public async Task AClear_LeavesTheBlock()
	{
		using IDisposable block = Level.BlockUndo("Edit trigger");

		Level.Clear();
		_ = _host.Write(author: null, "r1/a", "1");
		Assert.AreEqual(UndoOutcome.Refused, (await Level.UndoAsync(Token)).Outcome);

		Level.ClearOwnEntries();
		_ = _host.Write(author: null, "r1/a", "2");
		Assert.AreEqual(UndoOutcome.Refused, (await Level.UndoAsync(Token)).Outcome);
	}

	[TestMethod]
	public async Task TheRemovalOfTheHistory_EndsTheBlock()
	{
		IDisposable before = Level.BlockUndo("Edit trigger");
		_host.Tracker.RemoveHistory("level");
		IDisposable after = Level.BlockUndo("Edit trigger");

		Assert.IsEmpty(_host.Tracker.Timeline.Activity.Blocks);

		UndoHistory next = _host.Tracker.CreateHistory("level");
		next.Record(new RecordingUndoEntry("1"));

		Assert.IsTrue(next.CanUndo);
		Assert.AreEqual(UndoOutcome.Applied, (await next.UndoAsync(Token)).Outcome);

		before.Dispose();
		after.Dispose();
	}

	[TestMethod]
	public async Task TheBlock_IsTiedToNoFlowAndNoThread()
	{
		_ = _host.Write("ada", "r1/a", "1");
		IDisposable? block = null;

		// The group of the flow that began the block has nothing to do with it.
		using (_host.Tracker.BeginGroup("group", "ada"))
			block = Level.BlockUndo("Edit trigger");

		Assert.AreEqual(UndoOutcome.Refused, (await Level.UndoAsync(Token)).Outcome);

		Thread thread = new(block.Dispose);
		thread.Start();
		thread.Join();

		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(Token)).Outcome);
	}

	[TestMethod]
	public async Task ThePartInAnotherHistory_IsStillUndoneAlone()
	{
		using (_host.Tracker.BeginGroup("rename"))
		{
			Level.Record(new RecordingUndoEntry("level"));
			_host.Tree.Record(new RecordingUndoEntry("tree"));
		}

		using IDisposable block = Level.BlockUndo("Edit trigger");

		Assert.AreEqual(UndoOutcome.Refused, (await _host.Tree.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await _host.Tree.UndoHereOnlyAsync(_host.Tree.UndoSteps[0], Token)).Outcome);
	}

	[TestMethod]
	public void BlockUndo_RejectsABlankDescription()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => Level.BlockUndo(null!));
		Assert.ThrowsExactly<ArgumentException>(() => Level.BlockUndo(" "));
	}

	private sealed class WaitingEntry(Task check) : IUndoEntry
	{
		public string Description => "waits in its check";

		public async ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken)
		{
			await check;
			return UndoReadiness.Ready;
		}

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
	}
}
