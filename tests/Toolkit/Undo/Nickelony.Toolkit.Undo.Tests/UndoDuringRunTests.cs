namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers what other flows do while a run is in flight. Everything counts at its call: before the first entry it refuses
/// the run, and later it ends what the run writes over.
/// </summary>
[TestClass]
public sealed class UndoDuringRunTests
{
	private readonly UndoTestHost _host = new();

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	private UndoHistory Tree => _host.Tree;

	// ---- While the entries are checked.

	[TestMethod]
	public async Task ARecordOverAStepWhoseEntriesAreChecked_RefusesTheRun()
	{
		(GatedUndoCheck gate, RecordingUndoEntry checkedEntry, ValueTask<UndoResult> run) = await StartCheckAsync("r1/a");

		_ = _host.Write("grace", "r1/a", "typed");
		gate.Release();

		UndoResult result = await run;

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("typed", result.BlockingStep?.Description);
		Assert.DoesNotContain("undo checked", checkedEntry.Log);
		Assert.AreEqual("typed | checked", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public async Task ARecordBesideAStepWhoseEntriesAreChecked_LeavesTheRunAlone()
	{
		(GatedUndoCheck gate, _, ValueTask<UndoResult> run) = await StartCheckAsync("r1/a");

		_ = _host.Write("grace", "r1/b", "typed");
		gate.Release();

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.AreEqual("typed", UndoTestHost.Show(Level.UndoSteps));
		Assert.AreEqual("checked", UndoTestHost.Show(Level.RedoSteps));
	}

	// The record comes before the undo begins in time, so the redo that the undo makes is newer than the record.
	[TestMethod]
	public async Task ARecordOfTheAuthorWhileTheEntriesAreChecked_KeepsTheRedoOfTheRun()
	{
		(GatedUndoCheck gate, _, ValueTask<UndoResult> run) = await StartCheckAsync("r1/a");

		_ = _host.Write("ada", "r2/a", "typed");
		gate.Release();

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.AreEqual("checked", UndoTestHost.Show(Level.RedoSteps));
	}

	// The dispatcher takes the call later than the check ended, so only a question on its thread sees everything.
	[TestMethod]
	public async Task ARecordThatComesBeforeTheDispatcherRunsTheEntry_RefusesTheRun()
	{
		using DedicatedThreadDispatcher dispatcher = new();
		using ManualResetEventSlim isBusy = new();
		using ManualResetEventSlim goOn = new();

		RecordingUndoEntry entry = new("checked")
		{
			Author = "ada",
			Places = UndoPlaces.Of("r1/a"),
			Dispatcher = dispatcher,

			UndoCheck = () =>
			{
				// The user types on the thread of the dispatcher right after the check, before the entry gets its turn.
				dispatcher.Post(() =>
				{
					isBusy.Set();
					goOn.Wait();
					_ = _host.InOwnFlow(() => _host.Write("grace", "r1/a", "typed"));
				});

				return Task.FromResult(UndoReadiness.Ready);
			},
		};

		Level.Record(entry);

		Task<UndoResult> run = Task.Run(async () => await Level.UndoAsync(TestContext.CancellationToken), TestContext.CancellationToken);

		isBusy.Wait(TestContext.CancellationToken);
		goOn.Set();

		Assert.AreEqual(UndoOutcome.Refused, (await run).Outcome);
		Assert.AreEqual("typed - -", _host.Values);
	}

	[TestMethod]
	public async Task AGroupThatIsOpenOverAStepWhoseEntriesAreChecked_RefusesTheRun()
	{
		(GatedUndoCheck gate, _, ValueTask<UndoResult> run) = await StartCheckAsync("r1/a");
		using UndoGroup group = _host.Open("batch", "grace");

		_ = _host.Write("grace", "r1/a", "1", group);
		gate.Release();

		UndoResult result = await run;

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.IsTrue(result.BlockingStep?.IsInProgress);
	}

	// A step that a rule ended while its entries were checked never runs, and leaves only when nobody uses it any more.
	[TestMethod]
	public async Task AStepThatIsTakenAlongDuringItsCheck_IsRefusedAndIsDisposedOnlyThen()
	{
		(GatedUndoCheck gate, RecordingUndoEntry entry, ValueTask<UndoResult> run) = await StartCheckAsync("r1/a");

		DropOver("r1/a", Level);

		Assert.AreEqual(0, entry.DisposeCount, "The run still uses the entry.");

		gate.Release();
		UndoResult result = await run;

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("'checked' left the history in the meantime.", result.Message);
		Assert.DoesNotContain("undo checked", entry.Log);
		Assert.AreEqual(1, entry.DisposeCount);
		Assert.IsEmpty(Level.UndoSteps, "The step lies under a change that stays for good.");
	}

	// The other author moved the file while the entry was asked, so the undo of the move brings back what the entry needs.
	[TestMethod]
	public async Task AnObsoleteAnswerUnderAChangeThatCameMeanwhile_KeepsTheStep()
	{
		(GatedUndoCheck gate, RecordingUndoEntry entry, ValueTask<UndoResult> run) = await StartCheckAsync("r1/a");

		_ = _host.Write("grace", "r1/a", "moved");
		gate.Release(UndoReadiness.Obsolete("a.txt is gone."));

		UndoResult result = await run;

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("moved", result.BlockingStep?.Description);
		Assert.AreEqual("a.txt is gone. Undo 'moved' by 'grace' first; it came after 'checked'.", result.Message);
		Assert.AreEqual("moved | checked", UndoTestHost.Show(Level.UndoSteps));
		Assert.AreEqual(0, entry.DisposeCount);
	}

	// The step that is over the running one leaves alone, and the entries were asked before it came.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AStepWhoseEntriesWereCheckedBeforeAHistoryForgotItsOwnSteps_IsRefused(bool isGroup)
	{
		GatedUndoCheck gate = new();
		RecordingUndoEntry entry = new("checked") { Places = UndoPlaces.Of("r1/a"), UndoCheck = gate.CheckAsync };
		ValueTask<UndoResult> run;

		if (isGroup)
		{
			UndoGroup reverting = _host.Open("batch", "ada");
			Level.Record(entry, reverting);
			run = reverting.RevertAsync(TestContext.CancellationToken);
		}
		else
		{
			_host.Tracker.RecordSpanning(entry, [Level, Tree]);
			run = Level.UndoAsync(TestContext.CancellationToken);
		}

		await gate.Started;

		_ = _host.Write("grace", "r1/a", "typed");
		Level.ClearOwnEntries();
		gate.Release();

		Assert.AreEqual(UndoOutcome.Refused, (await run).Outcome);
		Assert.DoesNotContain("undo checked", entry.Log);
		Assert.AreEqual(1, entry.DisposeCount);
		Assert.AreEqual("typed - -", _host.Values);
	}

	// The step was asked before the change over it came, and that change stays for good, so nothing under the step can run.
	[TestMethod]
	public async Task AStepUnderAChangeThatAHistoryForgotDuringTheCheck_TakesTheStepsUnderItAlong()
	{
		GatedUndoCheck gate = new();
		_host.Tracker.RecordSpanning(new RecordingUndoEntry("under") { Places = UndoPlaces.Of("r1/a") }, [Level, Tree]);
		_host.Tracker.RecordSpanning(new RecordingUndoEntry("checked") { Places = UndoPlaces.Of("r1/a"), UndoCheck = gate.CheckAsync }, [Level, Tree]);

		ValueTask<UndoResult> run = Level.UndoAsync(TestContext.CancellationToken);
		await gate.Started;

		_ = _host.Write("grace", "r1/a", "typed");
		Level.ClearOwnEntries();
		gate.Release();

		Assert.AreEqual(UndoOutcome.Refused, (await run).Outcome);
		Assert.IsEmpty(Level.UndoSteps);
		Assert.IsEmpty(Tree.UndoSteps);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AGroupThatIsTakenAlongDuringTheCheckOfItsRevert_IsRefusedAndLeavesNoStep(bool isBlocked)
	{
		GatedUndoCheck gate = new();
		RecordingUndoEntry entry = new("checked") { Places = UndoPlaces.Of("r1/a"), UndoCheck = gate.CheckAsync };
		UndoGroup reverting = _host.Open("batch", "ada");

		Level.Record(entry, reverting);
		ValueTask<UndoResult> revert = reverting.RevertAsync(TestContext.CancellationToken);
		await gate.Started;

		DropOver("r1/a", Level);
		Assert.AreEqual(0, entry.DisposeCount, "The revert still uses the entry.");

		gate.Release(isBlocked ? UndoReadiness.Blocked("The file is open elsewhere.") : UndoReadiness.Ready);
		UndoResult result = await revert;

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.EndsWith(
			"Some or all of \"batch\" stays in the document with no step to undo, because a history ended at a permanent delete.",
			result.Message
		);

		Assert.DoesNotContain("undo checked", entry.Log);
		Assert.IsEmpty(Level.UndoSteps, "The group lies under a change that stays for good.");
		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public async Task AStepThatIsTakenAlongInAnotherHistory_IsNotCutByTheUndoOfOnePart()
	{
		GatedUndoCheck gate = new();
		UndoHistory text = _host.Tracker.CreateHistory("text");

		using (_host.Tracker.BeginGroup("move", "ada"))
		{
			Level.Record(new RecordingUndoEntry("level") { Places = UndoPlaces.Of("r1/a"), UndoCheck = gate.CheckAsync });
			text.Record(new RecordingUndoEntry("text"));
		}

		ValueTask<UndoResult> run = Level.UndoHereOnlyAsync(Level.UndoSteps[0], TestContext.CancellationToken);
		await gate.Started;

		DropOver("r1/a", text);
		gate.Release();

		Assert.AreEqual(UndoOutcome.Refused, (await run).Outcome);
		Assert.IsEmpty(text.UndoSteps, "The part of the text lies under a change that stays for good.");
		Assert.IsEmpty(Level.UndoSteps);
	}

	[TestMethod]
	public async Task ADiscardOfAStepWhoseEntriesAreChecked_WaitsForTheRunAndRefusesIt()
	{
		(GatedUndoCheck gate, RecordingUndoEntry entry, ValueTask<UndoResult> run) = await StartCheckAsync("r1/a");

		Level.Discard(Level.UndoSteps[0], "a reload");

		Assert.AreEqual(0, entry.DisposeCount);

		gate.Release();

		Assert.AreEqual(UndoOutcome.Refused, (await run).Outcome);
		Assert.AreEqual(1, entry.DisposeCount);
		Assert.AreEqual("a reload", Level.BarrierDescription);
	}

	// The discard drops another step than the one that is checked, and the change of the group between the two stays with it.
	[TestMethod]
	public async Task ARedoUnderAChangeThatADiscardKeeps_IsRefused_WhileItsEntriesAreChecked()
	{
		bool isArmed = false;
		_ = _host.Write("ada", "r1/a", "painted", onCheck: () => _ = isArmed && _host.InOwnFlow(ChangeAndDiscard));

		_ = await Level.UndoAsync(TestContext.CancellationToken);
		isArmed = true;

		UndoResult redo = await Level.RedoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, redo.Outcome);
		Assert.AreEqual("imported imported -", _host.Values, "The document keeps the change of the group.");
		Assert.IsEmpty(Level.RedoSteps);

		bool ChangeAndDiscard()
		{
			_ = _host.Write("linus", "r1", "imported", _host.Open("batch", "linus"));
			_ = _host.Write("grace", "r1/b", "imported");
			Level.Discard(Level.UndoSteps[0], "a reload");
			return true;
		}
	}

	// ---- While an entry runs.

	// A record that comes while an entry runs counts as made after it, so it stays and ends the redo of what it overlaps.
	[TestMethod]
	public async Task ARecordAtThePlaceOfARunningUndo_StaysAndEndsItsRedo()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r1/a");

		_ = _host.Write("ada", "r1/a", "typed");

		running.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.AreEqual("typed", UndoTestHost.Show(Level.UndoSteps));
		Assert.IsEmpty(Level.RedoSteps);
	}

	// A step that is undone in two moves: what comes between them is written over by the second one.
	[TestMethod]
	public async Task ARecordBetweenTwoEntriesOfAStep_LeavesWithTheStep()
	{
		GatedUndoEntry second = new("second") { Places = UndoPlaces.Of("r1/b") };

		using (_host.Tracker.BeginGroup("two", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "first");
			Level.Record(second);
		}

		ValueTask<UndoResult> run = Level.UndoAsync(TestContext.CancellationToken);
		await second.UndoStarted;

		_ = _host.Write("grace", "r1/a", "typed");
		_ = _host.Write("grace", "r2/a", "beside");

		second.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.AreEqual("- - beside", _host.Values);
		Assert.AreEqual("beside", UndoTestHost.Show(Level.UndoSteps), "The entry wrote over what was typed, so no undo can bring back the state before it.");
		Assert.IsEmpty(Level.RedoSteps);
	}

	// The entry writes over the change in any case, so nothing that is forgotten meanwhile hides it.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ARecordBetweenTwoEntriesOfAStep_IsReportedAsWrittenOver_AlsoWhenItsHistoryForgetsIt(bool isForgotten)
	{
		List<string> events = [];
		Level.StepChanged += (_, args) => events.Add(string.Join(' ', ((object?[])[args.Kind, args.Step.Description, args.DropKind, args.RequestedBy]).OfType<object>()));

		using (_host.Tracker.BeginGroup("two", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "first");
			Tree.Record(new RecordingUndoEntry("second") { Author = "ada", Places = UndoPlaces.Of("r1/b"), OnUndo = WriteMeanwhile });
			_ = _host.Write("ada", "r2/a", "third");
		}

		events.Clear();
		UndoResult result = await Tree.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreEqual("- - after", _host.Values);
		Assert.AreEqual(isForgotten ? string.Empty : "after", UndoTestHost.Show(Level.UndoSteps));

		string[] ends = ["Dropped over Barrier ada", .. isForgotten ? (string[])["Dropped after Cleared"] : []];
		Assert.AreSequenceEqual(["Recorded over", "Recorded after", .. ends, "Undone two ada", "Dropped two RedoEnded"], events);

		if (isForgotten)
			Assert.AreEqual("the undo of \"two\"", Level.BarrierDescription);

		void WriteMeanwhile() => _host.InOwnFlow(() =>
		{
			_ = _host.Write("grace", "r1/a", "over");
			_ = _host.Write("grace", "r2/a", "after");

			if (isForgotten)
				Level.ClearOwnEntries();

			return true;
		});
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task AStepThatWroteOverARecord_IsNamedByEachOfItsHistories_AlsoWhenItHasNoRedo(bool hasRedo)
	{
		using (_host.Tracker.BeginGroup("two", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "first", hasRedo: hasRedo);
			_ = _host.Write("ada", "r1/b", "second", history: _host.Tree, onUndo: () => _host.InOwnFlow(() => _host.Write("grace", "r1/a", "typed")));
		}

		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(TestContext.CancellationToken)).Outcome);

		Assert.AreEqual("the undo of \"two\"", Level.BarrierDescription);
		Assert.AreEqual("the undo of \"two\"", _host.Tree.BarrierDescription);
	}

	[TestMethod]
	public async Task AChangeOfAnOpenGroupBetweenTwoEntriesOfAStep_LeavesNoStepOfTheRest()
	{
		GatedUndoEntry second = new("second") { Places = UndoPlaces.Of("r1/b") };
		UndoGroup group = _host.Open("batch", "linus");

		using (_host.Tracker.BeginGroup("two", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "first");
			Level.Record(second);
		}

		ValueTask<UndoResult> run = Level.UndoAsync(TestContext.CancellationToken);
		await second.UndoStarted;

		_ = _host.Write("linus", "r1/a", "typed", group);
		_ = _host.Write("linus", "r2/a", "beside", group);

		second.ReleaseUndo();
		_ = await run;
		group.Dispose();

		Assert.AreEqual("- - beside", _host.Values);
		Assert.IsEmpty(Level.UndoSteps, "The entry wrote over one change of the group, so an undo of the other one would be half of the action.");
	}

	// The step is undone when the run ends, and what is undone has nothing left to discard.
	[TestMethod]
	public async Task ADiscardOfAStepWhoseUndoRuns_LeavesItsRedo()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r1/a");

		Level.Discard(Level.UndoSteps[0], "a reload");
		running.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.AreEqual("running", UndoTestHost.Show(Level.RedoSteps));
		Assert.IsNull(Level.BarrierDescription);
	}

	// The change over the place of the undo stays with the discarded step, and a redo would write over it.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ADiscardOfAStepOverAChangeAtThePlaceOfARunningUndo_EndsItsRedo(bool isInGroup)
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r1/a");

		_ = _host.Write("linus", "r1", "imported", isInGroup ? _host.Open("batch", "linus") : null);
		_ = _host.Write("grace", "r1/b", "over");
		Level.Discard(Level.UndoSteps[0], "a reload");

		running.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.IsEmpty(Level.RedoSteps);
	}

	[TestMethod]
	public async Task ABarrierDuringARun_CountsAtItsCall()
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

		Assert.AreEqual(UndoCaptureOutcome.Recorded, drag.Commit());
		Assert.AreEqual("drag", UndoTestHost.Show(Level.UndoSteps), "The barrier took a part of the group, so the rest is no step.");

		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("- 1 -", _host.Values);
	}

	[TestMethod]
	public async Task AClearDuringARun_LeavesWhatAGroupChangesAfterIt()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r2/a");
		UndoGroup group = _host.Open("batch", "linus");
		_ = _host.Write("linus", "r1/b", "0", group);

		Level.Clear();
		_ = _host.Write("linus", "r1/b", "1", group);

		running.ReleaseUndo();
		_ = await run;
		group.Dispose();

		Assert.AreEqual("batch", UndoTestHost.Show(Level.UndoSteps));
		Assert.IsEmpty(Level.RedoSteps);

		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("- 0 -", _host.Values);
	}

	// The redo list holds the step until its redo ended, although the document has the change already.
	[TestMethod]
	public async Task AStepWhoseRedoRuns_LeavesWithTheLaterChangeOverItThatStaysForGood()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> undo) = await StartUndoAsync("r1/a");
		running.ReleaseUndo();
		_ = await undo;

		ValueTask<UndoResult> redo = Level.RedoAsync(TestContext.CancellationToken);
		await running.RedoStarted;

		_ = _host.Write("grace", "r1/a", "over");
		Level.Discard(Level.UndoSteps[0], "a reload");
		running.ReleaseRedo();

		Assert.AreEqual(UndoOutcome.Applied, (await redo).Outcome);
		Assert.IsEmpty(Level.UndoSteps, "The undo of the step would throw away the change over it.");
		Assert.IsEmpty(Level.RedoSteps);
		Assert.IsTrue(Level.IsDirty);
	}

	// A change that stays for good keeps everything under it, whether that came before the run or during it.
	[TestMethod]
	public async Task ARecordDuringARun_LeavesWithTheLaterChangeOverItThatStaysForGood()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r2/a");

		_ = _host.Write("ada", "r1/a", "P");
		DropOver("r1/a", Level);

		running.ReleaseUndo();
		_ = await run;

		Assert.IsEmpty(Level.UndoSteps, "The undo of P would throw away the change over it.");
		Assert.IsTrue(Level.IsDirty);
	}

	[TestMethod]
	public async Task ARecordDuringARunThatFails_LeavesWithTheLaterChangeOverIt()
	{
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		UndoGroup group = _host.Open("batch", "linus");

		Level.Record(
			UndoEntryFactory.Create(
				"fails",
				async _ =>
				{
					started.SetResult();
					await gate.Task;
					throw new IOException("The disk is full.");
				},
				_ => ValueTask.CompletedTask
			)
		);

		ValueTask<UndoResult> run = Level.UndoAsync(TestContext.CancellationToken);
		await started.Task;

		_ = _host.Write("ada", "r1/a", "y");
		_ = _host.Write("linus", "r1/a", "z", group);
		gate.SetResult();

		Assert.AreEqual(UndoOutcome.Failed, (await run).Outcome);
		group.Dispose();

		Assert.IsEmpty(Level.UndoSteps);
		Assert.AreEqual("z - -", _host.Values);
	}

	[TestMethod]
	public async Task TheByteBudget_LeavesAStepThatRuns_UntilTheRunEnds()
	{
		UndoHistory small = _host.Tracker.CreateHistory("small", new UndoHistoryOptions { MaxEstimatedBytes = 6 });
		GatedUndoCheck gate = new();

		RecordingUndoEntry old = new("old") { Author = "ada", Places = UndoPlaces.Of("r2/a"), EstimatedBytes = 3, UndoCheck = gate.CheckAsync };
		small.Record(old);

		ValueTask<UndoResult> run = small.UndoAsync(TestContext.CancellationToken);
		await gate.Started;

		small.Record(new RecordingUndoEntry("next") { Author = "grace", Places = UndoPlaces.Of("r1/a"), EstimatedBytes = 5 });

		Assert.AreEqual(0, old.DisposeCount, "The run still uses the entry.");

		gate.Release();

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.AreEqual(1, old.DisposeCount);
		Assert.IsEmpty(small.RedoSteps);
		Assert.AreEqual("next", UndoTestHost.Show(small.UndoSteps));
	}

	// ---- Which step a run takes that had to wait.

	/// <param name="change">How the history hears of the change that comes while the undo waits.</param>
	[TestMethod]
	[DataRow("record")]
	[DataRow("merge")]
	[DataRow("amend")]
	[DataRow("spanning")]
	[DataRow("group")]
	public async Task AnUndoThatWaited_LeavesWhatCameAfterTheCall(string change)
	{
		(GatedUndoEntry running, ValueTask<UndoResult> first) = await StartUndoAsync("r2/a");
		ValueTask<UndoResult> waiting = Level.UndoAsync(TestContext.CancellationToken);

		RecordOver("r1", change);
		string expected = UndoTestHost.Show(Level.UndoSteps.SkipLast(1));

		running.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await first).Outcome);

		AssertIsTooLate(await waiting, Level.UndoSteps[0].Description);
		Assert.AreEqual(expected, UndoTestHost.Show(Level.UndoSteps));
		Assert.AreEqual("running", UndoTestHost.Show(Level.RedoSteps));

		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(TestContext.CancellationToken)).Outcome, "The next call asks for it.");
	}

	/// <param name="isAmended">Whether the host extends the entry, or the entry takes in a record.</param>
	/// <param name="call">Which call waits for the step.</param>
	[TestMethod]
	[DataRow(false, "undo")]
	[DataRow(true, "undo")]
	[DataRow(true, "undo of the step")]
	[DataRow(true, "undo here only")]
	[DataRow(true, "undo of the author")]
	public async Task AnUndoThatWaited_LeavesTheStepThatWentOnAfterTheCall(bool isAmended, string call)
	{
		RecordingUndoEntry typing = new("typing") { Author = "ada", Places = UndoPlaces.Of("r1/a"), MergesWith = _ => true };
		Level.Record(typing);

		UndoStep step = Level.UndoSteps[0];
		(GatedUndoEntry running, ValueTask<UndoResult> first) = await StartUndoAsync("r2/a");

		ValueTask<UndoResult> waiting = call switch
		{
			"undo of the step" => Level.UndoAsync(step, TestContext.CancellationToken),
			"undo here only" => Level.UndoHereOnlyAsync(step, TestContext.CancellationToken),
			"undo of the author" => Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken),
			_ => Level.UndoAsync(TestContext.CancellationToken),
		};

		if (isAmended)
			Assert.IsTrue(Level.TryAmendNewest(typing, () => { }));
		else
			Level.Record(new RecordingUndoEntry("more typing") { Author = "ada", Places = UndoPlaces.Of("r1/a") });

		running.ReleaseUndo();
		_ = await first;

		AssertIsTooLate(await waiting, "typing");
		Assert.AreEqual("typing", UndoTestHost.Show(Level.UndoSteps));
		Assert.DoesNotContain("undo typing", typing.Log);
	}

	// A change in a group has the number of its record, and only the commit makes the step.
	[TestMethod]
	public async Task AnUndoThatWaited_LeavesTheGroupThatEndedAfterTheCall()
	{
		UndoGroup group = _host.Open("batch", "ada");
		_ = _host.Write("ada", "r1/a", "1", group);

		(GatedUndoEntry running, ValueTask<UndoResult> first) = await StartUndoAsync("r2/a");
		ValueTask<UndoResult> waiting = Level.UndoAsync(TestContext.CancellationToken);

		group.Dispose();
		running.ReleaseUndo();
		_ = await first;

		AssertIsTooLate(await waiting, "batch");
		Assert.AreEqual("1 - -", _host.Values);
	}

	[TestMethod]
	public async Task AnUndoThatWaitedForAnotherHistory_LeavesTheStepThatIsTheNewestByThen()
	{
		_host.Tracker.RecordSpanning(new RecordingUndoEntry("spanning") { Places = UndoPlaces.Of("r1") }, [Level, Tree]);
		(GatedUndoEntry running, ValueTask<UndoResult> first) = await StartUndoAsync("r2/a", Tree);

		ValueTask<UndoResult> waiting = Level.UndoAsync(TestContext.CancellationToken);
		_ = _host.Write("grace", "r1/a", "typed");

		running.ReleaseUndo();
		_ = await first;

		AssertIsTooLate(await waiting, "typed");
		Assert.AreEqual("typed | spanning", UndoTestHost.Show(Level.UndoSteps));
	}

	// The step that came can lie in a history that is busy for long, and the answer is known without it.
	[TestMethod]
	public async Task AnUndoWhoseTurnComesTooLate_DoesNotWaitForTheHistoriesOfTheNewerStep()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> first) = await StartUndoAsync("r2/a");
		(GatedUndoEntry runningInTree, ValueTask<UndoResult> inTree) = await StartUndoAsync("r2/a", Tree);

		ValueTask<UndoResult> waiting = Level.UndoAsync(TestContext.CancellationToken);
		_host.Tracker.RecordSpanning(new RecordingUndoEntry("spanning") { Places = UndoPlaces.Of("r1") }, [Level, Tree]);

		running.ReleaseUndo();
		_ = await first;

		AssertIsTooLate(await waiting, "spanning");
		Assert.IsFalse(inTree.IsCompleted);

		runningInTree.ReleaseUndo();
		_ = await inTree;
	}

	[TestMethod]
	public async Task TheUndoOfAnAuthorThatWaited_TakesTheStepUnderTheNewOnesOfOthers()
	{
		_ = _host.Write("ada", "r1/a", "1");

		(GatedUndoEntry running, ValueTask<UndoResult> first) = await StartUndoAsync("r2/a");
		ValueTask<UndoResult> waiting = Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);
		_ = _host.Write("grace", "r1/b", "2");

		running.ReleaseUndo();
		_ = await first;

		Assert.AreEqual("1", (await waiting).Description);
		Assert.AreEqual("- 2 -", _host.Values);
	}

	[TestMethod]
	public async Task CallsThatWait_TakeOneStepEach_InTheirOrder()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("ada", "r1/b", "2");

		(GatedUndoEntry running, ValueTask<UndoResult> first) = await StartUndoAsync("r2/a");
		ValueTask<UndoResult>[] waiting = [.. Enumerable.Range(0, 4).Select(index => index < 2 ? Level.UndoAsync() : Level.RedoAsync())];

		running.ReleaseUndo();
		_ = await first;

		string?[] taken = [(await waiting[0]).Description, (await waiting[1]).Description, (await waiting[2]).Description, (await waiting[3]).Description];

		Assert.AreSequenceEqual(["2", "1", "1", "2"], taken);
		Assert.AreEqual("1 2 -", _host.Values);
	}

	private static void AssertIsTooLate(UndoResult result, string description)
	{
		Assert.AreEqual(UndoOutcome.Refused, result.Outcome, result.Message);
		Assert.AreEqual(description, result.Description);
		Assert.AreEqual($"'{description}' came or changed after this undo was asked for, so it stays. Ask for the undo again to include it.", result.Message);

		Assert.IsFalse(result.IsPermanent);
		Assert.IsNull(result.Step, "A host can offer to discard the step of a refusal.");
		Assert.IsNull(result.BlockingStep);
	}

	// ---- Saves.

	// Nothing tells whether the file holds the document from before the run, from after it or from the middle.
	[TestMethod]
	public async Task ASaveDuringARun_LosesTheSavedPointUntilTheNextSave()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r2/a");

		Level.MarkSaved();
		Assert.IsTrue(Level.IsDirty);

		running.ReleaseUndo();
		_ = await run;
		Assert.IsTrue(Level.IsDirty);

		running.ReleaseRedo();
		_ = await Level.RedoAsync(TestContext.CancellationToken);
		Assert.IsTrue(Level.IsDirty);

		Level.MarkSaved();
		Assert.IsFalse(Level.IsDirty);
	}

	// No entry was called yet, so the document is the one that the lists describe.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ASaveWhileTheEntriesAreChecked_IsExact(bool isBlocked)
	{
		(GatedUndoCheck gate, _, ValueTask<UndoResult> run) = await StartCheckAsync("r1/a");

		Level.MarkSaved();
		Assert.IsFalse(Level.IsDirty);

		gate.Release(isBlocked ? UndoReadiness.Blocked("The file is open elsewhere.") : UndoReadiness.Ready);
		_ = await run;

		Assert.AreEqual(!isBlocked, Level.IsDirty);

		if (!isBlocked)
			_ = await Level.RedoAsync(TestContext.CancellationToken);

		Assert.IsFalse(Level.IsDirty);
	}

	// The entry can write its place before the change or after it, so the state from before the change is no known one.
	[TestMethod]
	[DataRow("record", false)]
	[DataRow("record", true)]
	[DataRow("merge", false)]
	[DataRow("amend", false)]
	[DataRow("spanning", false)]
	[DataRow("group", false)]
	public async Task AChangeAtThePlaceOfARunningEntry_LosesTheSavedPointUntilTheNextSave(string change, bool isRedo)
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r1/a");

		if (isRedo)
		{
			running.ReleaseUndo();
			_ = await run;

			run = Level.RedoAsync(TestContext.CancellationToken);
			await running.RedoStarted;
		}

		Assert.IsFalse(Tree.IsDirty);
		RecordOver("r1", change);

		running.ReleaseUndo();
		running.ReleaseRedo();
		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);

		await UndoAllAsync();
		Assert.IsTrue(Level.IsDirty);
		Assert.IsFalse(Tree.IsDirty, "The entry wrote nothing in the other document.");

		Level.MarkSaved();
		Assert.IsFalse(Level.IsDirty);
	}

	// The document held what the entry wrote when it was saved, and the redo brings what the change wrote.
	[TestMethod]
	[DataRow("record")]
	[DataRow("merge")]
	[DataRow("amend")]
	[DataRow("spanning")]
	[DataRow("group")]
	public async Task ASaveBehindAChangeAtThePlaceOfARunningEntry_IsNoStateThatTheRedoOfTheChangeReturnsTo(string change)
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r1/a");

		RecordOver("r1", change);
		running.ReleaseUndo();
		_ = await run;

		Level.MarkSaved();
		Assert.IsFalse(Level.IsDirty, "The file holds the document, whichever of the two wrote last.");

		_ = await Level.UndoAsync(TestContext.CancellationToken);
		Assert.AreEqual(UndoOutcome.Applied, (await Level.RedoAsync(TestContext.CancellationToken)).Outcome);

		Assert.IsTrue(Level.IsDirty);
		Assert.AreEqual(change == "spanning", Tree.IsDirty, "Nobody saved the tree, which holds the change of a spanning entry again.");
	}

	// The change was made on what the entry had not taken back yet, so its undo brings that back under the older steps.
	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task ASaveBehindTheUndoOfAChangeAtThePlaceOfARunningEntry_IsNoStateThatTheStepsUnderItReturnTo(bool isInGroup)
	{
		UndoGroup group = _host.Open("older", "ada");

		_ = _host.Write("ada", "r1/a", "older", isInGroup ? group : null);
		_ = _host.Write("ada", "r1/a", "running", onUndo: () => _host.InOwnFlow(() => _host.Write("grace", "r1/a", "typed")));

		// The flow of the group may undo what lies over it, and everyone else waits for its end.
		foreach (string step in (string[])["running", "typed"])
			Assert.AreEqual(step, (await _host.InFlowOf(group, () => Level.UndoAsync(TestContext.CancellationToken))).Description);

		Assert.AreEqual("running - -", _host.Values);
		group.Dispose();

		_ = _host.Write("bob", "r2/a", "elsewhere");
		_host.Save();

		_ = await Level.ForAuthor("bob").UndoAsync(TestContext.CancellationToken);
		_ = await Level.ForAuthor("bob").RedoAsync(TestContext.CancellationToken);
		Assert.IsFalse(Level.IsDirty, "The step came after that change.");

		_ = await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);
		_ = await Level.ForAuthor("ada").RedoAsync(TestContext.CancellationToken);

		Assert.AreEqual("older - elsewhere", _host.Values);
		Assert.IsTrue(Level.IsDirty);
	}

	[TestMethod]
	public async Task ASaveBehindAChangeAtThePlaceOfARunningSpanningEntry_IsNoSuchStateInAnyOfItsHistories()
	{
		GatedUndoEntry running = new("running") { Places = UndoPlaces.Of("r1/a") };
		_host.Tracker.RecordSpanning(running, [Level, Tree]);

		ValueTask<UndoResult> run = Level.UndoAsync(TestContext.CancellationToken);
		await running.UndoStarted;

		RecordOver("r1", "spanning");
		running.ReleaseUndo();
		_ = await run;

		Level.MarkSaved();
		Tree.MarkSaved();

		_ = await Level.UndoAsync(TestContext.CancellationToken);
		_ = await Level.RedoAsync(TestContext.CancellationToken);

		Assert.IsTrue(Level.IsDirty);
		Assert.IsTrue(Tree.IsDirty);
	}

	// The older entry stands for the newer change as well, so what is not known about the one is not known about the other.
	[TestMethod]
	public async Task AChangeThatMergesIntoAnOlderOne_AtThePlaceOfARunningEntry_LeavesTheOlderOneInAnUnknownState()
	{
		RecordingUndoEntry older = new("older") { Author = "ada", Places = UndoPlaces.Of("r1"), MergesWith = _ => true };
		GatedUndoEntry running = new("running") { Author = "grace", Places = UndoPlaces.Of("r2") };

		Level.Record(running);
		Level.Record(older);

		ValueTask<UndoResult> run = Level.ForAuthor("grace").UndoAsync(TestContext.CancellationToken);
		await running.UndoStarted;

		Level.Record(new RecordingUndoEntry("newer") { Author = "ada", Places = UndoPlaces.Of("r2"), MergesWith = _ => true });
		running.ReleaseUndo();
		_ = await run;

		Assert.AreEqual("older", UndoTestHost.Show(Level.UndoSteps));
		Level.MarkSaved();

		_ = await Level.UndoAsync(TestContext.CancellationToken);
		_ = await Level.RedoAsync(TestContext.CancellationToken);
		Assert.IsTrue(Level.IsDirty);
	}

	[TestMethod]
	[DataRow("record")]
	[DataRow("merge")]
	[DataRow("amend")]
	[DataRow("spanning")]
	[DataRow("group")]
	public async Task AChangeBesideARunningEntry_KeepsTheSavedPoint(string change)
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r2/a");

		RecordOver("r1", change);
		running.ReleaseUndo();
		_ = await run;

		Assert.IsTrue(Level.IsDirty);

		await UndoAllAsync();
		Assert.IsFalse(Level.IsDirty);
		Assert.IsFalse(Tree.IsDirty);
	}

	[TestMethod]
	public async Task ASaveDuringARunOnAnotherHistory_IsExact()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r2/a", Tree);

		_ = _host.Write("ada", "r1/a", "1");
		Level.MarkSaved();
		_ = _host.Write("ada", "r1/a", "2");

		running.ReleaseUndo();
		_ = await run;
		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.IsFalse(Level.IsDirty);
	}

	[TestMethod]
	public async Task ASaveBehindAClearDuringARun_DoesNotHideTheChangeThatCameAfterIt()
	{
		(GatedUndoEntry running, ValueTask<UndoResult> run) = await StartUndoAsync("r2/a", Tree);
		UndoGroup group = _host.Open("batch", "linus");

		_host.Tracker.Clear();
		Level.MarkSaved();
		_ = _host.Write("linus", "r1/a", "edited", group);

		running.ReleaseUndo();
		_ = await run;
		group.Dispose();

		Assert.IsTrue(Level.IsDirty);
	}

	[TestMethod]
	public async Task ASaveInTheMiddleOfAGroupChange_LosesThePoint()
	{
		UndoGroup group = _host.Open("batch", "linus");
		IUndoEntry typing = _host.Write("linus", "r1/a", "1", group);

		Level.MarkSaved();
		Assert.IsFalse(Level.TryAmendNewest(typing, static () => { }, group), "The file holds the entry as it is.");

		_ = _host.Write("linus", "r1/a", "2", group);
		group.Dispose();
		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.IsTrue(Level.IsDirty, "The file holds the first half of the change, which no step reaches.");
	}

	// ---- Who waits for a place.

	[TestMethod]
	[DataRow("blocked")]
	[DataRow("canceled")]
	public async Task ARunThatChangesNothing_TellsThatItsPlacesAreFreeAgain(string end)
	{
		GatedUndoCheck gate = new();
		using CancellationTokenSource source = new();
		Level.Record(new RecordingUndoEntry("checked") { Places = UndoPlaces.Of("r1/a"), UndoCheck = gate.CheckAsync });

		ValueTask<UndoResult> run = Level.UndoAsync(source.Token);
		await gate.Started;

		Assert.IsFalse(Level.TryBeginGroup("batch", UndoPlaces.Of("r1/a"), out _, out UndoStep? holder));
		Assert.AreEqual("checked", holder?.Description);

		int changedCount = 0;
		Level.Changed += (_, _) => changedCount++;

		if (end == "canceled")
			await source.CancelAsync();

		gate.Release(end == "blocked" ? UndoReadiness.Blocked("The file is open elsewhere.") : UndoReadiness.Ready);

		Assert.AreEqual(end == "blocked" ? UndoOutcome.Refused : UndoOutcome.Canceled, (await run).Outcome);
		Assert.AreEqual(1, changedCount);
		Assert.IsTrue(Level.TryBeginGroup("batch", UndoPlaces.Of("r1/a"), out UndoGroup? group, out _));
		group.Dispose();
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

	private async Task UndoAllAsync()
	{
		while (Level.CanUndo)
			Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(TestContext.CancellationToken)).Outcome);
	}

	/// <summary>Makes a change of a place in one of the ways in which a history hears of it.</summary>
	private void RecordOver(string place, string change)
	{
		RecordingUndoEntry Create(string name) => new(name) { Author = "ada", Places = UndoPlaces.Of(place), MergesWith = _ => change == "merge" };

		RecordingUndoEntry entry = Create("older");

		switch (change)
		{
			case "spanning":
				_host.Tracker.RecordSpanning(entry, [Level, Tree]);
				break;

			case "group":
				using (_host.Tracker.BeginGroup("batch", "ada"))
					Level.Record(entry);

				break;

			default:
				Level.Record(entry);
				break;
		}

		if (change == "merge")
			Level.Record(Create("newer"));

		if (change == "amend")
			Assert.IsTrue(Level.TryAmendNewest(entry, () => { }));
	}

	/// <summary>Records a step and starts its undo, whose check waits until the test answers it.</summary>
	private async Task<(GatedUndoCheck Gate, RecordingUndoEntry Entry, ValueTask<UndoResult> Run)> StartCheckAsync(string place)
	{
		GatedUndoCheck gate = new();
		RecordingUndoEntry entry = new("checked") { Author = "ada", Places = UndoPlaces.Of(place), UndoCheck = gate.CheckAsync };
		Level.Record(entry);

		ValueTask<UndoResult> run = Level.UndoAsync(TestContext.CancellationToken);
		await gate.Started;

		return (gate, entry, run);
	}

	/// <summary>
	/// Changes a place in a history and in the tree, where a barrier then keeps the change for good, so what lies under it in
	/// the history has to leave.
	/// </summary>
	private void DropOver(string place, UndoHistory history)
	{
		_host.Tracker.RecordSpanning(new RecordingUndoEntry("over") { Places = UndoPlaces.Of(place) }, [history, Tree]);
		Tree.RecordBarrier("a permanent delete", UndoPlaces.Of(place));
	}
}
