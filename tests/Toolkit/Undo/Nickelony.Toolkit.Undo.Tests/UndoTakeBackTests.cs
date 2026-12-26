namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers a step of several entries of which a later one cannot run: those that ran run back, so the step stays where it was,
/// and only a step that cannot go back ends as a failure.
/// </summary>
[TestClass]
public sealed class UndoTakeBackTests
{
	private readonly UndoTestHost _host = new();
	private readonly List<string> _events = [];

	// Whether the entry that stops the run refuses, which a test ends to show that the step still runs.
	private bool _isBusy = true;

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	private UndoHistory Tree => _host.Tree;

	// The entries write on one place, so only the reverse order leads back to the last value.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AnEntryThatRefuses_LeavesTheStepAndTheDocumentAsTheyWere(bool redo)
	{
		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1", onUndo: redo ? null : RefuseIfBusy);
			_ = _host.Write("ada", "r1/a", "2");
			_ = _host.Write("ada", "r1/a", "3", onRedo: redo ? RefuseIfBusy : null);
		}

		await PrepareAsync(redo);
		_host.Save();

		string values = _host.Values;
		string lists = ShowLists();
		Follow();

		UndoResult result = await RunAsync(redo);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("The file is busy.", result.Message);
		Assert.AreEqual("step", result.Step?.Description);
		Assert.IsNull(result.Exception);

		Assert.AreEqual(values, _host.Values);
		Assert.AreEqual(lists, ShowLists());
		Assert.IsFalse(Level.IsDirty, "The document is the one that was saved.");
		Assert.IsNull(Level.BarrierDescription);
		Assert.AreSequenceEqual([$"{(redo ? "redo" : "undo")} Refused"], _events);

		_isBusy = false;
		Assert.AreEqual(UndoOutcome.Applied, (await RunAsync(redo)).Outcome);
		Assert.AreEqual(redo ? "3 - -" : "- - -", _host.Values);
	}

	[TestMethod]
	public async Task ACancellation_DoesNotStopTheWayBack()
	{
		using CancellationTokenSource source = new();
		RecordingUndoEntry last = new("last");

		using (_host.Tracker.BeginGroup("step"))
		{
			Level.Record(new RecordingUndoEntry("first") { UndoFailure = new UndoRefusedException(UndoReadiness.Blocked("busy")), OnUndo = source.Cancel });
			Level.Record(last);
		}

		Assert.AreEqual(UndoOutcome.Refused, (await Level.UndoAsync(source.Token)).Outcome);
		Assert.AreSequenceEqual(["check-undo last", "undo last", "check-redo last", "redo last"], last.Log);
		Assert.IsFalse(last.SawCancellation);
		Assert.IsTrue(Level.CanUndo);
	}

	[TestMethod]
	[DataRow("no redo", "one of them has no way back. What else stays as it is now: last.")]
	[DataRow("check", "last: The disk is gone.")]
	[DataRow("throws", "The disk is full.")]
	public async Task AnEntryThatCannotRunBack_LeavesAFailure(string reason, string expected)
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("document");

		RecordingUndoEntry last = new("last")
		{
			CanRedo = reason != "no redo",
			RedoReadiness = reason == "check" ? UndoReadiness.Blocked("The disk is gone.") : UndoReadiness.Ready,
			RedoFailure = reason == "throws" ? new IOException("The disk is full.") : null,
		};

		using (tracker.BeginGroup("step"))
		{
			history.Record(new RecordingUndoEntry("first") { UndoFailure = new UndoRefusedException(UndoReadiness.Blocked("busy")) });
			history.Record(last);
		}

		UndoResult result = await history.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.AreEqual(
			$"An entry stopped after an earlier child of 'step' had changed state: busy. What ran before it could not be taken back: {expected}",
			result.Message
		);

		Assert.IsInstanceOfType<UndoRefusedException>(result.Exception?.InnerException);
		Assert.HasCount(reason == "throws" ? 1 : 0, faults);
		Assert.AreEqual("the failed undo of \"step\"", history.BarrierDescription);
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task AnExceptionThatEndsAsAFailure_ReachesTheHostInTheResultAlone()
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("document");
		IOException failure = new("The disk is full.");

		using (tracker.BeginGroup("step"))
		{
			history.Record(new RecordingUndoEntry("first") { ChecksContent = true, UndoFailure = failure });
			history.Record(new RecordingUndoEntry("last") { CanRedo = false });
		}

		UndoResult result = await history.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.AreSame(failure, result.Exception?.InnerException);
		Assert.IsEmpty(faults);
	}

	[TestMethod]
	public async Task AnEntryThatCannotRunBack_NamesWhatStaysWithIt()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		using (history.Tracker.BeginGroup("step"))
		{
			history.Record(new RecordingUndoEntry("first") { UndoFailure = new UndoRefusedException(UndoReadiness.Blocked("busy")) });
			history.Record(new RecordingUndoEntry("second") { RedoReadiness = UndoReadiness.Blocked("The disk is gone.") });
			history.Record(new RecordingUndoEntry("third"));
			history.Record(new RecordingUndoEntry("fourth"));
		}

		UndoResult result = await history.UndoAsync(TestContext.CancellationToken);

		Assert.EndsWith("second: The disk is gone. What else stays as it is now: third, fourth.", result.Message);
	}

	// An undo that ends in the middle of a capture knows the state before it, and nothing knows the way back to the state after it.
	[TestMethod]
	public async Task ACaptureWithAnEntryInItsMiddle_HasNoWayBack()
	{
		UndoGroup group = _host.Tracker.BeginGroup("step", "ada");
		_ = _host.Write("ada", "r1/a", "1", onUndo: RefuseIfBusy);

		UndoCaptureHandle<string[]> drag = _host.Capture("drag", "ada", "r1/a");
		_ = _host.Write("ada", "r1/a", "2");
		_host.Set("r1/a", "3");
		_ = drag.Commit();
		group.Dispose();

		UndoResult result = await RunAsync(redo: false);

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.AreEqual("1 - -", _host.Values);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AChangeOverAnEntryThatRan_IsNotWrittenOver(bool isBarrier)
	{
		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1", onUndo: TypeAndRefuse);
			_ = _host.Write("ada", "r1/b", "2");
		}

		UndoResult result = await RunAsync(redo: false);

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.EndsWith("Another change came over '2' meanwhile.", result.Message);
		Assert.AreEqual("1 typed -", _host.Values);
		Assert.IsEmpty(Level.UndoSteps);

		void TypeAndRefuse()
		{
			_ = _host.InOwnFlow(() => _host.Write("grace", "r1/b", "typed"));

			if (isBarrier)
				Level.RecordBarrier("permanent delete");

			RefuseIfBusy();
		}
	}

	// The entry was asked before the change came, so it does not know of it. Its run would throw away what was typed.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AChangeOverAnEntryThatLooksAndIsStillToRun_StaysAndRefusesTheRun(bool redo)
	{
		bool isArmed = false;

		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			_ = _host.Write("ada", redo ? "r2/a" : "r1/a", "1", onRedo: Type, checksContent: true);
			_ = _host.Write("ada", redo ? "r1/a" : "r2/a", "2", onUndo: Type, checksContent: true);
		}

		await PrepareAsync(redo);
		isArmed = true;

		UndoResult result = await RunAsync(redo);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.StartsWith($"Another change came over '{(redo ? 2 : 1)}' meanwhile.", result.Message);
		Assert.AreEqual(redo ? "typed - -" : "typed - 2", _host.Values);
		Assert.AreEqual(redo ? "undo typed, redo " : "undo typed | step, redo ", ShowLists());

		if (redo)
			return;

		Assert.AreEqual("typed", result.BlockingStep?.Description);
		Assert.AreEqual(UndoOutcome.Applied, (await RunAsync(redo: false)).Outcome);

		isArmed = false;
		Assert.AreEqual(UndoOutcome.Applied, (await RunAsync(redo: false)).Outcome);
		Assert.AreEqual("- - -", _host.Values);

		void Type() => _ = isArmed && _host.InOwnFlow(() => _host.Write("grace", "r1/a", "typed")) is not null;
	}

	// The step leaves both lists meanwhile, and with it the step over it, which no list tells of any more.
	[TestMethod]
	[DataRow("barrier")]
	[DataRow("clear")]
	[DataRow("remove")]
	public async Task AChangeOverAnEntryThatLooksAndIsStillToRun_Stays_AlsoWhenTheStepIsGone(string end)
	{
		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1", checksContent: true);
			_ = _host.Write("ada", "r2/a", "2", history: Tree, onUndo: () => _host.InOwnFlow(TypeAndEnd));
		}

		UndoResult result = await RunAsync(redo: false);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome, result.Message);
		Assert.AreEqual("typed - 2", _host.Values);
		Assert.Contains($"{(end == "clear" ? "A clear ended the history of" : "Another change came over")} '1' meanwhile.", result.Message);

		bool TypeAndEnd()
		{
			if (end == "clear")
			{
				_host.Set("r1/a", "typed");
				Level.Clear();

				return true;
			}

			_ = _host.Write("grace", "r1/a", "typed");

			switch (end)
			{
				case "barrier":
					Level.RecordBarrier("a conversion");
					break;
				default:
					_host.Tracker.RemoveHistory(Tree.Key);
					break;
			}

			return true;
		}
	}

	[TestMethod]
	[DataRow("barrier")]
	[DataRow("clear own")]
	[DataRow("record and discard")]
	public async Task AnEntryWhosePlaceNobodyChanged_RunsBack_AlsoWhenTheStepIsGone(string end)
	{
		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1", onUndo: RefuseIfBusy);
			_ = _host.Write("ada", "r1/b", "2", onUndo: () => _host.InOwnFlow(End));
		}

		UndoResult result = await RunAsync(redo: false);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome, result.Message);
		Assert.AreEqual("The file is busy. 'step' left the history in the meantime.", result.Message);
		Assert.AreEqual(end == "record and discard" ? "1 2 elsewhere" : "1 2 -", _host.Values);
		Assert.DoesNotContain("step", UndoTestHost.Show(Level.UndoSteps));

		bool End()
		{
			switch (end)
			{
				case "barrier":
					Level.RecordBarrier("a permanent delete", UndoPlaces.Of("r1/a"));
					break;
				case "clear own":
					Level.ClearOwnEntries();
					break;
				default:
					_ = _host.Write("ada", "r2/a", "elsewhere");
					Level.Discard(Level.UndoSteps[1], "a reload");
					break;
			}

			return true;
		}
	}

	// Its place holds what it left there itself, because what came before its turn is gone.
	[TestMethod]
	public async Task AnEntryThatWroteOverAChange_RunsBack()
	{
		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1", onUndo: RefuseIfBusy);
			_ = _host.Write("ada", "r1/b", "2");
			_ = _host.Write("ada", "r2/a", "3", onUndo: () => _host.InOwnFlow(() => _host.Write("grace", "r1/b", "typed")));
		}

		UndoResult result = await RunAsync(redo: false);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome, result.Message);
		Assert.AreEqual("1 2 3", _host.Values);
		Assert.IsTrue(Level.IsDirty);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AStepOfTwoHistoriesBetweenStepsOfOthers_KeepsItsPlace(bool isHereOnly)
	{
		_ = _host.Write("grace", "r2/a", "under");

		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			Tree.Record(new RecordingUndoEntry("tree") { Author = "ada", Places = UndoPlaces.Of("r1/a") });
			_ = _host.Write("ada", "r1/a", "1", onUndo: RefuseIfBusy);
			_ = _host.Write("ada", "r1/b", "2", onUndo: () => _host.InOwnFlow(() => _host.Write("linus", "r2/a", "meanwhile")));
		}

		Tree.Record(new RecordingUndoEntry("over") { Author = "grace", Places = UndoPlaces.Of("r2/a") });
		UndoStep step = Level.UndoSteps[0];

		UndoResult result = isHereOnly
			? await Level.UndoHereOnlyAsync(step, TestContext.CancellationToken)
			: await Level.UndoAsync(step, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("1 2 meanwhile", _host.Values);
		Assert.AreEqual("meanwhile | step | under", UndoTestHost.Show(Level.UndoSteps));
		Assert.AreEqual("over | step", UndoTestHost.Show(Tree.UndoSteps));
		Assert.AreSame(step, Level.UndoSteps[1]);

		_isBusy = false;
		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(step, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("over", UndoTestHost.Show(Tree.UndoSteps), "The step is whole again.");
	}

	// An entry that changed something and says that it did not breaks its promise, which only an entry that looks finds out.
	[TestMethod]
	[DataRow(false, UndoOutcome.Refused)]
	[DataRow(true, UndoOutcome.Failed)]
	public async Task AnEntryThatRefusesAfterAChange_IsFoundOutByTheChecksOfTheOthers(bool checksContent, UndoOutcome expected)
	{
		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1", onUndo: ChangeAndRefuse);
			_ = _host.Write("ada", "r1/a", "2", checksContent: checksContent);
		}

		Assert.AreEqual(expected, (await RunAsync(redo: false)).Outcome);

		void ChangeAndRefuse()
		{
			_host.Set("r1/a", "broken");
			RefuseIfBusy();
		}
	}

	[TestMethod]
	[DataRow(true, false, UndoOutcome.Refused)]
	[DataRow(true, true, UndoOutcome.Failed)]
	[DataRow(false, false, UndoOutcome.Failed)]
	public async Task AnExceptionOfAnEntry_IsNoRefusal_UnlessItsCheckFindsNothingChanged(bool checksContent, bool isChanged, UndoOutcome expected)
	{
		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1", onUndo: ThrowOnce, checksContent: checksContent);
			_ = _host.Write("ada", "r1/b", "2");
		}

		UndoResult result = await RunAsync(redo: false);

		Assert.AreEqual(expected, result.Outcome);
		Assert.AreEqual("The disk is full.", result.Message);
		Assert.AreEqual(isChanged ? "broken - -" : expected == UndoOutcome.Refused ? "1 2 -" : "1 - -", _host.Values);

		void ThrowOnce()
		{
			if (isChanged)
				_host.Set("r1/a", "broken");

			throw new IOException("The disk is full.");
		}
	}

	[TestMethod]
	[DataRow(false, false, false)]
	[DataRow(true, false, false)]
	[DataRow(false, true, false)]
	[DataRow(true, true, false)]
	[DataRow(false, false, true)]
	[DataRow(true, false, true)]
	public async Task AnExceptionOfTheFirstEntry_IsARefusal_WhenItsCheckFindsNothingChanged(bool redo, bool isInAGroup, bool isTimeLimit)
	{
		List<Exception> faults = [];
		UndoHistory history = new UndoTracker(reportFault: faults.Add).CreateHistory("document");
		Exception failure = isTimeLimit ? new OperationCanceledException("The disk is full.") : new IOException("The disk is full.");

		RecordingUndoEntry entry = new("move") { ChecksContent = true };
		history.Record(new RecordingUndoEntry("older"));

		using (isInAGroup ? history.Tracker.BeginGroup("step") : null)
		{
			history.Record(redo ? entry : new RecordingUndoEntry("other"));
			history.Record(redo ? new RecordingUndoEntry("other") : entry);
		}

		if (redo)
		{
			_ = await history.UndoAsync(TestContext.CancellationToken);

			if (!isInAGroup)
				_ = await history.UndoAsync(TestContext.CancellationToken);
		}

		history.MarkSaved();
		entry.UndoFailure = entry.RedoFailure = failure;

		UndoResult result = await RunAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("The disk is full.", result.Message);
		Assert.AreEqual(isInAGroup ? "step" : "move", result.Step?.Description);
		Assert.AreSame(failure, faults.Single());
		Assert.IsNull(history.BarrierDescription);
		Assert.IsFalse(history.IsDirty);

		entry.UndoFailure = entry.RedoFailure = null;
		Assert.AreEqual(UndoOutcome.Applied, (await RunAsync()).Outcome);
		Assert.HasCount(1, faults);

		ValueTask<UndoResult> RunAsync() => redo ? history.RedoAsync(TestContext.CancellationToken) : history.UndoAsync(TestContext.CancellationToken);
	}

	[TestMethod]
	public async Task AnExceptionOfTheOnlyEntryThatChangedSomething_IsAFailure()
	{
		_ = _host.Write("ada", "r1/a", "1", onUndo: ChangeAndThrow, checksContent: true);

		Assert.AreEqual(UndoOutcome.Failed, (await RunAsync(redo: false)).Outcome);
		Assert.IsEmpty(Level.UndoSteps);

		void ChangeAndThrow()
		{
			_host.Set("r1/a", "broken");
			throw new IOException("The disk is full.");
		}
	}

	// The capture has no way back, and it needs none when nothing ran.
	[TestMethod]
	public async Task AnExceptionOfTheFirstEntryOverACaptureWithAnEntryInItsMiddle_IsARefusal()
	{
		bool isFull = true;
		UndoGroup group = _host.Tracker.BeginGroup("step", "ada");
		UndoCaptureHandle<string[]> drag = _host.Capture("drag", "ada", "r1/a");
		_ = _host.Write("ada", "r1/a", "2");
		_host.Set("r1/a", "3");
		_ = drag.Commit();
		_ = _host.Write("ada", "r1/b", "4", onUndo: ThrowIfFull, checksContent: true);
		group.Dispose();

		Assert.AreEqual(UndoOutcome.Refused, (await RunAsync(redo: false)).Outcome);
		Assert.AreEqual("3 4 -", _host.Values);

		isFull = false;
		_ = await RunAsync(redo: false);
		Assert.AreEqual("- - -", _host.Values);

		void ThrowIfFull()
		{
			if (isFull)
				throw new IOException("The disk is full.");
		}
	}

	[TestMethod]
	public async Task ADiscardWhileTheEntriesRun_EndsTheStepOnceEverythingIsBack()
	{
		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1", onUndo: RefuseIfBusy);
			_ = _host.Write("ada", "r1/b", "2", onUndo: () => Level.Discard(Level.UndoSteps[0], "a reload"));
		}

		Assert.AreEqual(UndoOutcome.Refused, (await RunAsync(redo: false)).Outcome);
		Assert.AreEqual("1 2 -", _host.Values);
		Assert.IsEmpty(Level.UndoSteps);
		Assert.AreEqual("a reload", Level.BarrierDescription);
	}

	// The other flow reads a state that nobody made, so its change leads back to nothing that was there.
	[TestMethod]
	public async Task ACaptureThatBeganInTheMiddle_LeavesNoStep()
	{
		UndoCaptureHandle<string[]>? drag = null;

		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1", onUndo: BeginAndRefuse);
			_ = _host.Write("ada", "r1/b", "2");
		}

		Assert.AreEqual(UndoOutcome.Refused, (await RunAsync(redo: false)).Outcome);
		_host.Set("r1/b", "3");
		Assert.AreEqual(UndoCaptureOutcome.NoStep, drag?.Commit());

		void BeginAndRefuse()
		{
			drag = _host.InOwnFlow(() => _host.Capture("drag", "grace", "r1/b"));
			RefuseIfBusy();
		}
	}

	[TestMethod]
	public async Task ACallThatWaitsForAHistory_FindsTheStepWhereItWas()
	{
		GatedUndoEntry gated = new("gated") { Author = "ada" };

		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1", onUndo: RefuseIfBusy);
			Tree.Record(gated);
		}

		gated.ReleaseUndo();
		ValueTask<UndoResult> run = Level.UndoAsync(TestContext.CancellationToken);
		await gated.RedoStarted;

		// The entry of the level has stopped the run, and the one of the tree is on its way back.
		Task<UndoResult> waiting = Task.Run(async () => await Level.UndoAsync(TestContext.CancellationToken), TestContext.CancellationToken);
		await Task.Delay(50, TestContext.CancellationToken);

		Assert.IsFalse(waiting.IsCompleted);
		Assert.IsTrue(Level.IsDirty);
		_isBusy = false;
		gated.ReleaseRedo();

		Assert.AreEqual(UndoOutcome.Refused, (await run).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await waiting).Outcome);
		Assert.AreEqual("- - -", _host.Values);
	}

	// An entry can stand for the step of another history, whose lane its run takes inside the lanes of the outer one.
	[TestMethod]
	public async Task AnEntryThatRunsAnotherHistory_RunsThatOneBackToo()
	{
		UndoHistory inner = _host.Tracker.CreateHistory("inner");
		_ = _host.Write("ada", "r2/a", "inner", history: inner);

		using (_host.Tracker.BeginGroup("step", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1", onUndo: RefuseIfBusy);
			Level.Record(UndoEntryFactory.Create("outer", async token => _ = await inner.UndoAsync(token), async token => _ = await inner.RedoAsync(token)));
		}

		Assert.AreEqual(UndoOutcome.Refused, (await RunAsync(redo: false)).Outcome);
		Assert.AreEqual("1 - inner", _host.Values);
		Assert.IsTrue(inner.CanUndo);

		// Nobody holds one of the lanes any more.
		_isBusy = false;
		Assert.AreEqual(UndoOutcome.Applied, (await inner.UndoAsync(TestContext.CancellationToken)).Outcome);
	}

	[TestMethod]
	public async Task ARevertOfAGroup_CommitsTheGroupOnceEverythingIsBack()
	{
		UndoGroup group = _host.Open("batch", "ada");
		_ = _host.Write("ada", "r1/a", "1", group, onUndo: RefuseIfBusy);
		_ = _host.Write("ada", "r1/b", "2", group);

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("The file is busy.", result.Message);
		Assert.AreEqual("1 2 -", _host.Values);
		Assert.AreEqual("batch", UndoTestHost.Show(Level.UndoSteps));

		_isBusy = false;
		Assert.AreEqual(UndoOutcome.Applied, (await RunAsync(redo: false)).Outcome);
		Assert.AreEqual("- - -", _host.Values);
	}

	private void RefuseIfBusy()
	{
		if (_isBusy)
			throw new UndoRefusedException(UndoReadiness.Blocked("The file is busy."));
	}

	/// <summary>Undoes the step when a test is about its redo, for which nothing refuses.</summary>
	private async Task PrepareAsync(bool redo)
	{
		if (!redo)
			return;

		_isBusy = false;
		Assert.AreEqual(UndoOutcome.Applied, (await RunAsync(redo: false)).Outcome);
		_isBusy = true;
	}

	private async Task<UndoResult> RunAsync(bool redo) =>
		redo ? await Level.RedoAsync(TestContext.CancellationToken) : await Level.UndoAsync(TestContext.CancellationToken);

	private void Follow()
	{
		Level.StepChanged += (_, args) => _events.Add($"{args.Kind} {args.Step.Description}");
		_host.Tracker.RunCompleted += (_, args) => _events.Add($"{(args.IsRedo ? "redo" : "undo")} {args.Result.Outcome}");
	}

	private string ShowLists() => $"undo {UndoTestHost.Show(Level.UndoSteps)}, redo {UndoTestHost.Show(Level.RedoSteps)}";
}
