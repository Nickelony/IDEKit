namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoFailureTests
{
	[TestMethod]
	public async Task UndoAsync_OfAnEntryThatThrows_DropsItSetsABarrierAndReportsTheFailure()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry older = new("older");
		IOException failure = new("The file is gone.");
		RecordingUndoEntry entry = new("move") { UndoFailure = failure };

		history.Record(older);
		history.Record(entry);

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.AreEqual("The file is gone.", result.Message);
		Assert.AreSame(failure, result.Exception);
		Assert.IsFalse(history.CanUndo, "The older entries were made for a state that is gone.");
		Assert.IsFalse(history.CanRedo);
		Assert.AreEqual(1, entry.DisposeCount);
		Assert.AreEqual(1, older.DisposeCount);

		UndoResult next = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.NothingToApply, next.Outcome);
		Assert.AreEqual("Nothing to undo after the failed undo of \"move\".", next.Message);
	}

	[TestMethod]
	public async Task RedoAsync_OfAnEntryThatThrows_SetsABarrierThatNamesTheRedo()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("move") { RedoFailure = new InvalidOperationException("No.") });
		_ = await history.UndoAsync();

		UndoResult result = await history.RedoAsync();

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.IsFalse(history.CanRedo);

		history.Record(new RecordingUndoEntry("later"));
		_ = await history.UndoAsync();

		UndoResult after = await history.UndoAsync();

		Assert.AreEqual("Nothing to undo after the failed redo of \"move\".", after.Message);
	}

	[TestMethod]
	public async Task UndoAsync_OfAnEntryWhoseCheckThrows_FailsWithABarrier()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("older"));
		history.Record(new RecordingUndoEntry("entry") { CheckFailure = new InvalidOperationException("The check failed.") });

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_OfAFailedChildOfAGroup_FailsTheWholeGroupAndSetsABarrierOnEveryHistory()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<string> log = [];

		RecordingUndoEntry first = new("child a", log);
		RecordingUndoEntry second = new("child b", log) { UndoFailure = new IOException("disk") };

		a.Record(new RecordingUndoEntry("older a", log));

		using (tracker.BeginGroup("Step"))
		{
			a.Record(first);
			b.Record(second);
		}

		UndoResult result = await a.UndoAsync();

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.IsFalse(a.CanUndo);
		Assert.IsFalse(b.CanUndo);
		Assert.AreEqual(1, first.DisposeCount);
		Assert.AreEqual(1, second.DisposeCount);

		Assert.AreEqual("Nothing to undo after the failed undo of \"Step\".", (await b.UndoAsync()).Message);
	}

	[TestMethod]
	public async Task UndoAsync_OfAnEntryThatRefusesBeforeItChangedAnything_KeepsTheHistoryAsItWas()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		RecordingUndoEntry older = new("older");
		RecordingUndoEntry entry = new("move") { UndoFailure = new UndoRefusedException(UndoReadiness.Blocked("The path exists.")) };

		history.Record(older);
		history.Record(entry);

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("The path exists.", result.Message);

		Assert.AreSequenceEqual(["move", "older"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.AreEqual(0, entry.DisposeCount);
	}

	[TestMethod]
	public async Task UndoAsync_OfAnEntryThatRefusesAsObsolete_DropsItWithNoBarrier()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("move") { UndoFailure = new UndoRefusedException(UndoReadiness.Obsolete("Gone.")) };

		history.Record(new RecordingUndoEntry("older"));
		history.Record(entry);

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual(1, entry.DisposeCount);

		Assert.AreSequenceEqual(["older"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task UndoAsync_OfAnEntryThatWasCanceledBeforeItsFirstChange_CausesNoBarrier()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		using CancellationTokenSource source = new();

		history.Record(new RecordingUndoEntry("older"));
		history.Record(new RecordingUndoEntry("move") { UndoFailure = new OperationCanceledException(source.Token) });

		await source.CancelAsync();

		UndoResult result = await history.UndoAsync(source.Token);

		Assert.AreEqual(UndoOutcome.Canceled, result.Outcome);
		Assert.AreSequenceEqual(["move", "older"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	// The message of an exception is code of the host like the entry that threw it.
	[TestMethod]
	public async Task AnExceptionWhoseMessageThrows_EndsTheRunAsAnyOther()
	{
		List<Exception> faults = [];

		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("document");
		SilentException silent = new();

		history.Record(new RecordingUndoEntry("move") { UndoFailure = silent });

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.AreEqual(nameof(SilentException), result.Message);
		Assert.AreSame(silent, result.Exception);
		Assert.HasCount(1, faults);
		Assert.IsEmpty(history.UndoSteps);

		Assert.IsTrue(history.TryBeginGroup("next", UndoPlaces.Everything, out UndoGroup? group, out _, "bob"), "The run left its places.");
		group.Dispose();
	}

	[TestMethod]
	public async Task ADispatcherThatThrowsAnExceptionWhoseMessageThrows_TookNoCall()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("move") { Dispatcher = new ThrowingDispatcher(new SilentException()) };

		history.Record(entry);

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("The dispatcher of 'move' did not take the call: SilentException", result.Message);
		Assert.IsTrue(history.CanUndo, "No entry ran, so nothing is damaged.");
	}

	// An entry that gives up on its own can have changed something, and only a refusal says that it did not.
	[TestMethod]
	[DataRow("undo")]
	[DataRow("check")]
	[DataRow("redo")]
	public async Task ACancellationThatTheCallerDidNotAskFor_IsAFailure(string call)
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		OperationCanceledException timeout = new("The share did not answer.");

		history.Record(new RecordingUndoEntry("older"));

		history.Record(
			new RecordingUndoEntry("move")
			{
				UndoFailure = call == "undo" ? timeout : null,
				CheckFailure = call == "check" ? timeout : null,
				RedoFailure = call == "redo" ? timeout : null,
			}
		);

		if (call == "redo")
			Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync()).Outcome);

		using CancellationTokenSource source = new();
		UndoResult result = await (call == "redo" ? history.RedoAsync(source.Token) : history.UndoAsync(source.Token));

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.AreEqual("The share did not answer.", result.Message);
		Assert.AreSame(timeout, result.Exception);
		Assert.IsNotNull(history.BarrierDescription);
		Assert.IsEmpty(history.UndoSteps);
	}

	[TestMethod]
	public async Task UndoAsync_WithATokenCanceledBeforeTheCall_ReportsCanceledAndTouchesNothing()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("move");

		using CancellationTokenSource source = new();

		history.Record(entry);
		await source.CancelAsync();

		UndoResult result = await history.UndoAsync(source.Token);

		Assert.AreEqual(UndoOutcome.Canceled, result.Outcome);
		Assert.DoesNotContain("undo move", entry.Log);
		Assert.IsTrue(history.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_OfAGroupCanceledAfterItsFirstChild_RunsTheLaterChildrenToTheEnd()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		using CancellationTokenSource source = new();

		List<string> log = [];

		RecordingUndoEntry first = new("first", log);
		RecordingUndoEntry second = new("second", log);

		// The children run in reverse order, so the second recorded child runs first and cancels the token.
		second.OnUndo = source.Cancel;

		using (tracker.BeginGroup("Step"))
		{
			history.Record(first);
			history.Record(second);
		}

		UndoResult result = await history.UndoAsync(source.Token);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, "A group half applied is worse than one applied.");
		Assert.IsFalse(first.SawCancellation, "The later child receives a token that is never canceled.");
		Assert.IsFalse(history.CanUndo);

		Assert.AreSequenceEqual(["check-undo second", "check-undo first", "undo second", "undo first"], log);
	}

	[TestMethod]
	public async Task UndoAsync_OfAGroupWhoseFirstChildIsCanceled_IsCanceledWithNoChange()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		using CancellationTokenSource source = new();

		using (tracker.BeginGroup("Step"))
		{
			history.Record(new RecordingUndoEntry("first"));
			history.Record(new RecordingUndoEntry("second") { UndoFailure = new OperationCanceledException(source.Token) });
		}

		await source.CancelAsync();

		UndoResult result = await history.UndoAsync(source.Token);

		Assert.AreEqual(UndoOutcome.Canceled, result.Outcome);
		Assert.AreEqual("Step", history.NextUndo?.Description);
	}

	[TestMethod]
	public async Task UndoAsync_OfAGroupWhoseLaterChildRefuses_FailsBecauseAnEarlierChildChanged()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		using (tracker.BeginGroup("Step"))
		{
			history.Record(new RecordingUndoEntry("later") { UndoFailure = new UndoRefusedException(UndoReadiness.Blocked("busy")) });
			history.Record(new RecordingUndoEntry("earlier"));
		}

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome, "The refusal came after the first child changed state.");
		Assert.AreEqual("An entry stopped after an earlier child of 'Step' had changed state: busy", result.Message);
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task RecordBarrier_EmptiesBothListsAndNamesItselfWhereTheListEnds()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		RecordingUndoEntry undone = new("undone");
		RecordingUndoEntry kept = new("kept");

		history.Record(undone);
		history.Record(kept);

		_ = await history.UndoAsync();

		history.RecordBarrier("permanent delete");

		Assert.IsFalse(history.CanUndo);
		Assert.IsFalse(history.CanRedo);
		Assert.AreEqual(1, undone.DisposeCount);
		Assert.AreEqual(1, kept.DisposeCount);

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.NothingToApply, result.Outcome);
		Assert.AreEqual("Nothing to undo after permanent delete.", result.Message);
	}

	[TestMethod]
	public async Task Clear_ForgetsEveryEntryWithNoBarrier()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.RecordBarrier("permanent delete");
		history.Record(new RecordingUndoEntry("b"));
		history.Clear();

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual("Nothing to undo.", result.Message);
	}

	[TestMethod]
	public void BarrierDescription_OfANewHistory_IsNull()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		Assert.IsNull(history.BarrierDescription);
	}

	[TestMethod]
	public void BarrierDescription_AfterRecordBarrier_HoldsTheDescriptionAndALaterBarrierReplacesIt()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.RecordBarrier("permanent delete");

		Assert.AreEqual("permanent delete", history.BarrierDescription);

		history.RecordBarrier("overwrite");

		Assert.AreEqual("overwrite", history.BarrierDescription);
	}

	[TestMethod]
	public async Task BarrierDescription_AfterAFailedRun_NamesTheFailedRunOnEveryHistoryOfTheEntry()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		using (tracker.BeginGroup("Step"))
		{
			a.Record(new RecordingUndoEntry("child a"));
			b.Record(new RecordingUndoEntry("child b") { UndoFailure = new IOException("disk") });
		}

		_ = await a.UndoAsync();

		Assert.AreEqual("the failed undo of \"Step\"", a.BarrierDescription);
		Assert.AreEqual("the failed undo of \"Step\"", b.BarrierDescription);
	}

	[TestMethod]
	public async Task BarrierDescription_AfterAFailedRedo_NamesTheRedo()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("move") { RedoFailure = new InvalidOperationException("No.") });

		_ = await history.UndoAsync();
		_ = await history.RedoAsync();

		Assert.AreEqual("the failed redo of \"move\"", history.BarrierDescription);
	}

	[TestMethod]
	public async Task BarrierDescription_AfterARefusal_StaysNull()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("move") { UndoFailure = new UndoRefusedException(UndoReadiness.Obsolete("Gone.")) });

		_ = await history.UndoAsync();

		Assert.IsNull(history.BarrierDescription);
	}

	[TestMethod]
	public void BarrierDescription_AfterDiscard_HoldsTheDescriptionOnEveryHistoryOfTheEntry()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		using (tracker.BeginGroup("Step"))
		{
			a.Record(new RecordingUndoEntry("child a"));
			b.Record(new RecordingUndoEntry("child b"));
		}

		a.Discard(a.UndoSteps[0], "an outside change");

		Assert.AreEqual("an outside change", a.BarrierDescription);
		Assert.AreEqual("an outside change", b.BarrierDescription);
	}

	[TestMethod]
	public void BarrierDescription_AfterClear_ReturnsToNull()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.RecordBarrier("permanent delete");
		history.Clear();

		Assert.IsNull(history.BarrierDescription);
	}

	[TestMethod]
	public void BarrierDescription_AfterTrackerClear_ReturnsToNull()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		history.RecordBarrier("permanent delete");
		tracker.Clear();

		Assert.IsNull(history.BarrierDescription);
	}

	[TestMethod]
	public async Task BarrierDescription_WhileAnEntryWaitsAboveTheBarrier_IsNullAndShowsAgainOnceTheEntryIsUndone()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.RecordBarrier("permanent delete");
		history.Record(new RecordingUndoEntry("later"));

		Assert.IsNull(history.BarrierDescription, "The list does not end at the barrier while an entry waits.");

		_ = await history.UndoAsync();

		Assert.AreEqual("permanent delete", history.BarrierDescription);
		Assert.AreEqual("Nothing to undo after permanent delete.", (await history.UndoAsync()).Message);
	}

	[TestMethod]
	public async Task BarrierDescription_AfterAnEvictionPastTheBarrier_IsNullAndTheRunnerSaysNothingToUndo()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxDepth = 2 });

		history.RecordBarrier("permanent delete");

		history.Record(new RecordingUndoEntry("one"));
		history.Record(new RecordingUndoEntry("two"));
		history.Record(new RecordingUndoEntry("three"));

		_ = await history.UndoAsync();
		_ = await history.UndoAsync();

		Assert.IsFalse(history.CanUndo);
		Assert.IsNull(history.BarrierDescription, "The oldest entry was evicted, so the list ends at the eviction.");
		Assert.AreEqual("Nothing to undo.", (await history.UndoAsync()).Message);
	}

	[TestMethod]
	public async Task BarrierDescription_AfterAnotherHistoryDroppedASpanningEntry_IsNullAndTheRunnerSaysNothingToUndo()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		a.RecordBarrier("old delete on a");

		using (tracker.BeginGroup("Step"))
		{
			a.Record(new RecordingUndoEntry("child a"));
			b.Record(new RecordingUndoEntry("child b"));
		}

		b.RecordBarrier("delete on b");

		Assert.IsFalse(a.CanUndo, "The barrier of b removed the spanning entry from a.");
		Assert.IsNull(a.BarrierDescription, "The list of a ends at the removal, not at its own barrier.");
		Assert.AreEqual("delete on b", b.BarrierDescription);
		Assert.AreEqual("Nothing to undo.", (await a.UndoAsync()).Message);
		Assert.AreEqual("Nothing to undo after delete on b.", (await b.UndoAsync()).Message);
	}

	[TestMethod]
	[DataRow("applied", null, "delete on b")]
	[DataRow("refused", null, "delete on b")]
	[DataRow("failed", "the failed undo of \"move\"", "the failed undo of \"move\"")]
	public async Task BarrierDescription_OfABarrierDuringASpanningRun_StaysInTheHistoryOfTheBarrier(string end, string? onA, string? onB)
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		RecordingUndoEntry move = new("move")
		{
			OnUndo = () => b.RecordBarrier("delete on b"),

			UndoFailure = end switch
			{
				"refused" => new UndoRefusedException(UndoReadiness.Blocked("busy")),
				"failed" => new IOException("The disk is full."),
				_ => null,
			},
		};

		tracker.RecordSpanning(move, [a, b]);
		_ = await a.UndoAsync();

		Assert.IsEmpty(a.UndoSteps);
		Assert.IsEmpty(a.RedoSteps);

		Assert.AreEqual(onA, a.BarrierDescription);
		Assert.AreEqual(onB, b.BarrierDescription);
	}

	[TestMethod]
	public async Task BarrierDescription_OfSeveralBarriersDuringASpanningRun_IsTheLastOneOfEachHistory()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		RecordingUndoEntry move = new("move")
		{
			OnUndo = () =>
			{
				b.RecordBarrier("first delete on b");
				a.RecordBarrier("delete on a");
				b.RecordBarrier("last delete on b");
			},

			UndoFailure = new UndoRefusedException(UndoReadiness.Blocked("busy")),
		};

		tracker.RecordSpanning(move, [a, b]);
		_ = await a.UndoAsync();

		Assert.IsFalse(a.CanUndo, "The barriers took the step along once it was free.");
		Assert.AreEqual("delete on a", a.BarrierDescription);
		Assert.AreEqual("last delete on b", b.BarrierDescription);
	}

	[TestMethod]
	public async Task BarrierDescription_OfABarrierThatAClearForgot_DoesNotComeBackWithTheEndOfARunOrACapture()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		RecordingUndoEntry move = new("move")
		{
			OnUndo = () =>
			{
				history.RecordBarrier("permanent delete");
				history.Clear();
			},
		};

		history.Record(move);
		_ = await history.UndoAsync();

		Assert.IsNull(history.BarrierDescription, "The end of the run says nothing about a barrier that is forgotten.");

		int value = 0;

		using UndoCaptureHandle<int> capture = history.BeginCapture(
			new UndoCaptureRequest<int>
			{
				Description = "drag",
				CaptureState = () => value,
				ApplyState = state => value = state,
			}
		);

		history.RecordBarrier("permanent delete");
		history.Clear();
		value = 1;

		Assert.AreEqual(UndoCaptureOutcome.NoStep, capture.Commit());
		Assert.AreEqual("\"drag\", which could not be recorded", history.BarrierDescription);
	}

	// The step in use is on the list until the run ends, and nothing that ended it before comes back over the last barrier.
	[TestMethod]
	[DataRow("barrier", false)]
	[DataRow("barrier", true)]
	[DataRow("clear", false)]
	[DataRow("clear", true)]
	[DataRow("discard", true)]
	public async Task BarrierDescription_OfTheLastBarrierDuringARun_StaysWhateverEndedTheStepBefore(string end, bool isInCheck)
	{
		UndoTestHost host = new();
		Action work = () => _ = host.InOwnFlow(EndTwice);

		_ = host.Write("ada", "r1/a", "1", onCheck: isInCheck ? work : null, onUndo: isInCheck ? null : work);
		_ = await host.Level.UndoAsync();

		Assert.IsEmpty(host.Level.UndoSteps);
		Assert.AreEqual("last", host.Level.BarrierDescription);

		bool EndTwice()
		{
			if (end == "clear")
				host.Level.Clear();
			else if (end == "discard")
				host.Level.Discard(host.Level.UndoSteps[0], "first");
			else
				host.Level.RecordBarrier("first", UndoPlaces.Of("r1"));

			host.Level.RecordBarrier("last", UndoPlaces.Of("r2"));
			return true;
		}
	}

	[TestMethod]
	public async Task BarrierDescription_OfABarrierAfterAnotherHistoryEndedTheStepOfTheRun_Stays()
	{
		UndoTestHost host = new();

		RecordingUndoEntry move = new("move")
		{
			Places = UndoPlaces.Of("r1"),

			OnUndo = () =>
			{
				host.Tree.RecordBarrier("first");
				host.Level.RecordBarrier("last", UndoPlaces.Of("r2"));
			},

			UndoFailure = new UndoRefusedException(UndoReadiness.Blocked("busy")),
		};

		host.Tracker.RecordSpanning(move, [host.Level, host.Tree]);
		_ = await host.Level.UndoAsync();

		Assert.IsEmpty(host.Level.UndoSteps);
		Assert.AreEqual("last", host.Level.BarrierDescription);
		Assert.AreEqual("first", host.Tree.BarrierDescription);
	}

	// The older step lies under the failed one in a single history, and is the oldest of the other one as well.
	[TestMethod]
	[DataRow(false, false)]
	[DataRow(false, true)]
	[DataRow(true, false)]
	[DataRow(true, true)]
	public async Task BarrierDescription_AfterAFailedRunThatTookAnOlderSharedStepAlong_NamesTheRunInBothHistories(bool isRevert, bool isBetweenInTree)
	{
		UndoTestHost host = new();
		UndoHistory[] both = [host.Level, host.Tree];

		host.Tracker.RecordSpanning(new RecordingUndoEntry("older") { Places = UndoPlaces.Of("r1") }, both);
		(isBetweenInTree ? host.Tree : host.Level).Record(new RecordingUndoEntry("between") { Places = UndoPlaces.Of("r1", "r2") });

		UndoGroup move = host.Open("move", "ada");
		RecordingUndoEntry failing = new("move") { Places = UndoPlaces.Of("r2"), UndoFailure = new IOException("The disk is full.") };
		host.Tracker.RecordSpanning(failing, both, move);

		if (isRevert)
			_ = await move.RevertAsync();

		move.Dispose();

		if (!isRevert)
			_ = await host.Level.UndoAsync();

		Assert.IsEmpty(host.Level.UndoSteps);
		Assert.IsEmpty(host.Tree.UndoSteps);

		string expected = isRevert ? "the failed revert of \"move\"" : "the failed undo of \"move\"";
		Assert.AreEqual(expected, host.Level.BarrierDescription);
		Assert.AreEqual(expected, host.Tree.BarrierDescription);
	}

	// The list ends at the older step, which no barrier took.
	[TestMethod]
	public async Task BarrierDescription_NamesWhatEndedTheLastStepThatLeft_AlsoWhenARunHeldThatStep()
	{
		UndoTestHost host = new();

		_ = host.Write("grace", "r2/a", "older");
		_ = host.Write("ada", "r1/a", "1", onCheck: () => _ = host.InOwnFlow(EndBoth));
		_ = await host.Level.ForAuthor("ada").UndoAsync();

		Assert.IsEmpty(host.Level.UndoSteps);
		Assert.AreEqual("first", host.Level.BarrierDescription);

		bool EndBoth()
		{
			host.Level.RecordBarrier("first", UndoPlaces.Of("r1"));
			host.Level.ClearOwnEntries();
			return true;
		}
	}

	// The older step lies under the discarded one, so it was the discard that ended the list there.
	[TestMethod]
	public async Task BarrierDescription_OfADiscardDuringARun_StaysWhenAnotherHistoryDropsTheStepUnderIt()
	{
		UndoTestHost host = new();

		host.Tracker.RecordSpanning(new RecordingUndoEntry("older") { Places = UndoPlaces.Of("r1/a") }, [host.Level, host.Tree]);
		_ = host.Write("ada", "r1/a", "1", onCheck: () => _ = host.InOwnFlow(EndBoth));
		_ = await host.Level.UndoAsync();

		Assert.IsEmpty(host.Level.UndoSteps);
		Assert.AreEqual("Reload", host.Level.BarrierDescription);

		bool EndBoth()
		{
			host.Level.Discard(host.Level.UndoSteps[0], "Reload");
			host.Tree.RecordBarrier("Import", UndoPlaces.Of("r1/a"));
			return true;
		}
	}

	// The group is the oldest step of the undo list, although its last change is the newest.
	[TestMethod]
	public async Task BarrierDescription_AfterTheStepAtTheEndOfTheUndoListLeft_NamesNoOlderDiscard()
	{
		UndoTestHost host = new();

		_ = host.Write("ada", "r1/a", "old");
		host.Level.Discard(host.Level.UndoSteps[0], "Reload");

		UndoGroup batch = host.Open("batch", "ada");
		host.Tracker.RecordSpanning(new RecordingUndoEntry("first") { Places = UndoPlaces.Of("r1/a") }, [host.Level, host.Tree], batch);
		_ = host.Write("grace", "r1/a", "over");
		host.Tracker.RecordSpanning(new RecordingUndoEntry("last") { Places = UndoPlaces.Of("r2/a") }, [host.Level, host.Tree], batch);
		batch.Dispose();

		Assert.AreEqual("over | batch", UndoTestHost.Show(host.Level.UndoSteps));
		host.Tree.Clear();
		_ = await host.Level.UndoAsync();

		Assert.IsEmpty(host.Level.UndoSteps);
		Assert.IsNull(host.Level.BarrierDescription);
	}

	[TestMethod]
	public async Task AnUndoInOneHistoryWhoseCheckThrows_EndsThatPartAlone()
	{
		UndoTestHost host = new();

		using (host.Tracker.BeginGroup("batch"))
		{
			host.Level.Record(new RecordingUndoEntry("here") { CheckFailure = new IOException("The disk is full.") });
			host.Tree.Record(new RecordingUndoEntry("there"));
		}

		Assert.AreEqual(UndoOutcome.Failed, (await host.Level.UndoHereOnlyAsync(host.Level.UndoSteps[0])).Outcome);

		Assert.IsEmpty(host.Level.UndoSteps);
		Assert.AreEqual("the failed undo of \"batch\"", host.Level.BarrierDescription);
		Assert.AreEqual("batch", UndoTestHost.Show(host.Tree.UndoSteps));
		Assert.IsNull(host.Tree.BarrierDescription);
		Assert.AreEqual(UndoOutcome.Applied, (await host.Tree.UndoAsync()).Outcome);
	}

	[TestMethod]
	public async Task BarrierDescription_OfAHistoryRemovedDuringARunThatFails_IsNull()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		history.Record(new RecordingUndoEntry("move") { UndoFailure = new IOException("gone"), OnUndo = () => tracker.RemoveHistory("level") });

		Assert.AreEqual(UndoOutcome.Failed, (await history.UndoAsync()).Outcome);
		Assert.IsNull(history.BarrierDescription);
		Assert.AreEqual("Nothing to undo.", (await history.UndoAsync()).Message);
	}

	[TestMethod]
	public async Task BarrierDescription_OfTheLastBarrierDuringARevert_StaysWhateverEndedTheGroupBefore()
	{
		UndoTestHost host = new();
		using UndoGroup group = host.Tracker.BeginGroup("batch", "ada");

		_ = host.Write("ada", "r1/a", "1", onCheck: () => _ = host.InOwnFlow(EndTwice));

		Assert.AreEqual(UndoOutcome.Refused, (await group.RevertAsync()).Outcome);
		Assert.IsEmpty(host.Level.UndoSteps);
		Assert.AreEqual("last", host.Level.BarrierDescription);

		bool EndTwice()
		{
			host.Level.RecordBarrier("first", UndoPlaces.Of("r1"));
			host.Level.RecordBarrier("last", UndoPlaces.Of("r2"));
			return true;
		}
	}

	[TestMethod]
	public async Task BarrierDescription_OfABarrierDuringARevertThatFails_NamesTheRevertOnEveryHistory()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		RecordingUndoEntry move = new("move")
		{
			OnUndo = () => b.RecordBarrier("delete on b"),
			UndoFailure = new IOException("The disk is full."),
		};

		using UndoGroup group = tracker.BeginGroup("Step");
		tracker.RecordSpanning(move, [a, b]);

		Assert.AreEqual(UndoOutcome.Failed, (await group.RevertAsync()).Outcome);
		Assert.AreEqual("the failed revert of \"Step\"", a.BarrierDescription);
		Assert.AreEqual("the failed revert of \"Step\"", b.BarrierDescription);
	}

	[TestMethod]
	public async Task BarrierDescription_AfterClearOwnEntries_IsNullAndTheRunnerSaysNothingToUndo()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.RecordBarrier("permanent delete");
		history.Record(new RecordingUndoEntry("later"));
		history.ClearOwnEntries();

		Assert.IsNull(history.BarrierDescription);
		Assert.AreEqual("Nothing to undo.", (await history.UndoAsync()).Message);
	}

	[TestMethod]
	public async Task BarrierDescription_AfterAnObsoleteEntryWasDropped_IsNullAndTheRunnerSaysNothingToUndo()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.RecordBarrier("permanent delete");
		history.Record(new RecordingUndoEntry("move") { UndoFailure = new UndoRefusedException(UndoReadiness.Obsolete("Gone.")) });

		Assert.AreEqual(UndoOutcome.Refused, (await history.UndoAsync()).Outcome);
		Assert.IsNull(history.BarrierDescription);
		Assert.AreEqual("Nothing to undo.", (await history.UndoAsync()).Message);
	}

	[TestMethod]
	public void BarrierDescription_AfterRemoveHistory_ReturnsToNull()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		history.RecordBarrier("permanent delete");
		tracker.RemoveHistory("document");

		Assert.IsNull(history.BarrierDescription);
	}

	[TestMethod]
	public async Task Changed_IsRaisedWhenTheVisibleBarrierDescriptionChangesAcrossBarrierRecordAndUndo()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		List<string?> seen = [];

		history.Changed += (_, _) => seen.Add(history.BarrierDescription);

		history.RecordBarrier("permanent delete");
		history.Record(new RecordingUndoEntry("later"));

		_ = await history.UndoAsync();

		Assert.AreSequenceEqual(["permanent delete", null, "permanent delete"], seen);
	}

	[TestMethod]
	public void Changed_IsRaisedAfterTheBarrierDescriptionIsSetAndAfterItIsCleared()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		List<string?> seen = [];

		history.Changed += (_, _) => seen.Add(history.BarrierDescription);

		history.RecordBarrier("permanent delete");
		history.Clear();

		Assert.AreSequenceEqual(["permanent delete", null], seen);
	}

	[TestMethod]
	public async Task RunCompleted_ReportsEveryUndoAndRedoWithItsResult_AndNoRevert()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		List<RunCompletedEventArgs> raised = [];

		tracker.RunCompleted += (_, e) => raised.Add(e);

		history.Record(new RecordingUndoEntry("move") { UndoReadiness = UndoReadiness.Blocked("busy") });

		_ = await history.UndoAsync();
		_ = await history.RedoAsync();

		using (UndoGroup group = tracker.BeginGroup("Script"))
		{
			history.Record(new RecordingUndoEntry("move"));
			_ = await group.RevertAsync();
		}

		Assert.HasCount(2, raised);
		Assert.AreEqual(UndoOutcome.Refused, raised[0].Result.Outcome);
		Assert.IsFalse(raised[0].IsRedo);
		Assert.AreSame(history, raised[0].History);
		Assert.AreEqual(UndoOutcome.NothingToApply, raised[1].Result.Outcome);
		Assert.IsTrue(raised[1].IsRedo);
	}

	[TestMethod]
	public async Task AnEntryThatGivesUpByTheTokenAfterAnotherOneOfTheGroupRan_IsAFailure()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		using CancellationTokenSource source = new();

		using (tracker.BeginGroup("group"))
		{
			history.Record(new RecordingUndoEntry("first") { UndoFailure = new OperationCanceledException(source.Token) });
			history.Record(new RecordingUndoEntry("second") { OnUndo = source.Cancel });
		}

		Assert.AreEqual(UndoOutcome.Failed, (await history.UndoAsync(source.Token)).Outcome);
	}

	private sealed class SilentException : Exception
	{
		public override string Message => throw new InvalidOperationException("The resources are gone.");
	}

	/// <summary>A dispatcher of another thread that refuses each call with an exception.</summary>
	private sealed class ThrowingDispatcher(Exception failure) : IUiDispatcher
	{
		public bool CheckAccess() => false;

		public void VerifyAccess() => throw failure;

		public void Invoke(Action callback) => throw failure;

		public TResult Invoke<TResult>(Func<TResult> callback) => throw failure;

		public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default) => throw failure;

		public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal) => throw failure;

		public IDisposable Schedule(TimeSpan delay, Action callback) => throw failure;
	}
}
