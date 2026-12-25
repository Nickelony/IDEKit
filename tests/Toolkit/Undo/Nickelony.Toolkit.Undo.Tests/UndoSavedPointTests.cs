namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoSavedPointTests
{
	[TestMethod]
	public void NewHistory_StartsAtItsSavedPoint()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public void MarkUnsaved_ForADocumentWithNoFileYet_ReportsUnsavedChanges()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.MarkUnsaved();

		Assert.IsTrue(history.IsDirty);

		history.MarkSaved();

		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task ClearOwnEntries_KeepsTheSavedPointOfAHistoryThatIsAtIt_AndAnUndoAndARedoReturnToIt()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a"));
			b.Record(new RecordingUndoEntry("change b"));
		}

		a.ClearOwnEntries();
		a.MarkSaved();

		Assert.IsFalse(a.IsDirty);

		_ = await a.UndoAsync();

		Assert.IsTrue(a.IsDirty);

		_ = await a.RedoAsync();

		Assert.IsFalse(a.IsDirty, "The redo returned to the state that was saved.");
	}

	[TestMethod]
	public void ClearOwnEntries_KeepsTheSavedPointWhileTheHistoryIsAtItAndDropsItOtherwise()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a"));
			b.Record(new RecordingUndoEntry("change b"));
		}

		a.Record(new RecordingUndoEntry("Typing"));
		a.MarkSaved();
		a.ClearOwnEntries();

		Assert.IsFalse(a.IsDirty, "The document kept its text, so it still is the saved one.");

		a.Record(new RecordingUndoEntry("More typing"));
		a.ClearOwnEntries();

		Assert.IsTrue(a.IsDirty, "The history was past its saved point when the entries went.");
	}

	// The entry under it writes over the change that stayed, and its redo does not bring that change back.
	[TestMethod]
	[DataRow("forgets its own")]
	[DataRow("obsolete")]
	public async Task ASaveBehindAStepThatLeftAlone_IsNoStateThatTheStepUnderItReturnsTo(string end)
	{
		UndoTestHost host = new();
		host.Tracker.RecordSpanning(new RecordingUndoEntry("shared") { Places = UndoPlaces.Of("r1"), ChecksContent = true }, [host.Level, host.Tree]);
		host.Level.Record(new RecordingUndoEntry("own") { Places = UndoPlaces.Of("r1"), UndoReadiness = UndoReadiness.Obsolete("The room is gone.") });

		if (end == "obsolete")
			_ = await host.Level.UndoAsync();
		else
			host.Level.ClearOwnEntries();

		Assert.AreEqual("shared", UndoTestHost.Show(host.Level.UndoSteps));

		host.Level.MarkSaved();
		host.Tree.MarkSaved();

		_ = await host.Level.UndoAsync();
		_ = await host.Level.RedoAsync();

		Assert.IsTrue(host.Level.IsDirty);
		Assert.IsFalse(host.Tree.IsDirty, "Nothing came over the change there.");

		await CheckALaterStepAsync(host);
	}

	// The entry over it was made after the change that left, so its undo brings that change back and not what the file holds.
	[TestMethod]
	[DataRow("forgets its own")]
	[DataRow("forgets its own during the undo")]
	[DataRow("obsolete")]
	public async Task ASaveBeforeAnUndoneStepThatLeftAlone_IsNoStateThatTheStepOverItReturnsTo(string end)
	{
		UndoTestHost host = new();
		RecordingUndoEntry own = new("own") { Places = UndoPlaces.Of("r1"), RedoReadiness = UndoReadiness.Obsolete("The room is gone.") };

		if (end == "forgets its own during the undo")
			own.OnUndo = host.Level.ClearOwnEntries;

		host.Level.Record(own);
		host.Tracker.RecordSpanning(new RecordingUndoEntry("shared") { Places = UndoPlaces.Of("r1"), ChecksContent = true }, [host.Level, host.Tree]);

		_ = await host.Level.UndoAsync();
		_ = await host.Level.UndoAsync();

		if (end == "obsolete")
			_ = await host.Level.RedoAsync();
		else if (end == "forgets its own")
			host.Level.ClearOwnEntries();

		Assert.AreEqual("shared", UndoTestHost.Show(host.Level.RedoSteps));
		Assert.IsFalse(host.Level.IsDirty);

		_ = await host.Level.RedoAsync();
		_ = await host.Level.UndoAsync();

		Assert.IsTrue(host.Level.IsDirty);
		Assert.IsFalse(host.Tree.IsDirty, "Nothing left from under the change there.");

		await CheckALaterStepAsync(host);
	}

	// Only what came before the loss is in doubt.
	private static async Task CheckALaterStepAsync(UndoTestHost host)
	{
		_ = host.Write("ada", "r1/a", "later");
		host.Level.MarkSaved();

		_ = await host.Level.UndoAsync();
		Assert.IsTrue(host.Level.IsDirty);

		_ = await host.Level.RedoAsync();
		Assert.IsFalse(host.Level.IsDirty, "The step came after the loss, so its redo returns to what was saved.");
	}

	[TestMethod]
	public async Task UndoBackToTheSavedEntry_ReportsNoUnsavedChanges_AndARedoPastItReportsSome()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.MarkSaved();

		Assert.IsFalse(history.IsDirty);

		history.Record(new RecordingUndoEntry("b"));

		Assert.IsTrue(history.IsDirty);

		_ = await history.UndoAsync();

		Assert.IsFalse(history.IsDirty, "The undo returned to the saved entry.");

		_ = await history.RedoAsync();

		Assert.IsTrue(history.IsDirty);
	}

	[TestMethod]
	public async Task UndoOfAMergedStep_ReturnsToTheSavedState()
	{
		UndoTestHost host = new();

		_ = host.Write("ada", "r1/a", "1", key: "drag");
		_ = host.Write("ada", "r1/a", "2", key: "drag");

		_ = await host.Level.UndoAsync();

		Assert.AreEqual("- - -", host.Values);
		Assert.IsFalse(host.Level.IsDirty);
	}

	[TestMethod]
	public async Task RedoBackToTheSavedEntry_ReportsNoUnsavedChanges()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b"));

		history.MarkSaved();

		_ = await history.UndoAsync();

		Assert.IsTrue(history.IsDirty);

		_ = await history.RedoAsync();

		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task UndoEverything_ReachesTheStateOfTheOpenedFile()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b"));

		Assert.IsTrue(history.IsDirty);

		_ = await history.UndoAsync();
		_ = await history.UndoAsync();

		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task Eviction_OfTheStateThatTheFileHolds_LosesTheSavedPoint()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxDepth = 2 });

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b"));
		history.Record(new RecordingUndoEntry("c"));

		_ = await history.UndoAsync();
		_ = await history.UndoAsync();

		Assert.IsTrue(history.IsDirty, "The state that the file opened in is gone, so undoing every entry reaches no saved state.");
	}

	[TestMethod]
	public async Task Eviction_AfterTheEntryOfTheSavedPoint_KeepsTheSavedPointReachable()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxDepth = 2 });

		history.Record(new RecordingUndoEntry("a"));
		history.MarkSaved();

		history.Record(new RecordingUndoEntry("b"));
		history.Record(new RecordingUndoEntry("c"));

		Assert.AreEqual(2, history.UndoSteps.Count, "The entry a was evicted.");

		_ = await history.UndoAsync();
		_ = await history.UndoAsync();

		Assert.IsFalse(history.IsDirty, "The state after a is the state below the oldest entry, so the undo of both returns to it.");
	}

	[TestMethod]
	public async Task Record_ThatClearsTheRedoListHoldingTheSavedState_LosesTheSavedPoint()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b"));

		history.MarkSaved();

		_ = await history.UndoAsync();

		Assert.IsTrue(history.IsDirty);

		history.Record(new RecordingUndoEntry("c"));
		_ = await history.UndoAsync();

		Assert.IsTrue(history.IsDirty, "The saved state sat on the redo list that the record cleared.");

		history.MarkSaved();

		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public void Barrier_LosesTheSavedPoint_UntilTheNextSave()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.MarkSaved();
		history.RecordBarrier("permanent delete");

		Assert.IsTrue(history.IsDirty);

		history.MarkSaved();

		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task Failure_LosesTheSavedPoint()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.MarkSaved();
		history.Record(new RecordingUndoEntry("b") { UndoFailure = new IOException("disk") });

		_ = await history.UndoAsync();

		Assert.IsTrue(history.IsDirty);
	}

	[TestMethod]
	public async Task Obsolete_DropOfTheNewestEntry_KeepsTheStateThatTheFileHolds()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b") { UndoReadiness = UndoReadiness.Obsolete("gone") });

		history.MarkSaved();

		_ = await history.UndoAsync();

		Assert.IsFalse(history.IsDirty, "A dropped entry changed no state.");
	}

	[TestMethod]
	public void Clear_KeepsTheStateOfTheHistory()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.MarkSaved();
		history.Clear();

		Assert.IsFalse(history.IsDirty);

		history.Record(new RecordingUndoEntry("b"));

		Assert.IsTrue(history.IsDirty);
	}

	// Both calls ask whether the document is halfway, so neither says "saved" where the other one would not.
	[TestMethod]
	[DataRow("nothing", false)]
	[DataRow("a group that holds a place", false)]
	[DataRow("a group with a saved change", false)]
	[DataRow("a capture", true)]
	[DataRow("an undo at work", true)]
	[DataRow("a save", true)]
	public async Task Clear_LosesTheSavedPoint_WhereMarkSavedLosesIt(string inProgress, bool isLost)
	{
		foreach (bool isClear in new[] { false, true })
		{
			UndoTestHost host = new();
			Action? act = null;

			_ = host.Write("ada", "r1/a", "1", onUndo: () => act?.Invoke());

			using UndoGroup? group = inProgress.StartsWith("a group", StringComparison.Ordinal) ? host.Open("group", "grace") : null;

			if (inProgress == "a group with a saved change")
				_ = host.Write("grace", "r1/b", "2", group);
			else if (group is not null)
				Assert.IsTrue(host.InOwnFlow(() => host.Level.TryBeginGroup("place", UndoPlaces.Of("r1/b"), out _, out _, "grace")));

			host.Save();
			act = () => Act(host, isClear);

			switch (inProgress)
			{
				case "a capture":
					UndoCaptureHandle<string[]> capture = host.Capture("drag", "grace", "r1/b");
					act();
					capture.EndUnchanged();
					break;

				case "an undo at work":
					_ = await host.Level.UndoAsync();
					break;

				case "a save":
					Assert.IsTrue(host.Level.TryBeginSave("save", out UndoSaveHandle? save, out _));
					save.EndReading();
					act();
					save.Complete();
					break;

				default:
					act();
					break;
			}

			Assert.AreEqual(isLost, host.Level.IsDirty, isClear ? "Clear" : "MarkSaved");
		}

		static void Act(UndoTestHost host, bool isClear)
		{
			if (isClear)
				host.Level.Clear();
			else
				host.Level.MarkSaved();
		}
	}

	[TestMethod]
	public async Task SpanningEntry_MovesTheSavedPointOfEveryHistoryItSits()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a"));
			b.Record(new RecordingUndoEntry("change b"));
		}

		Assert.IsTrue(a.IsDirty);
		Assert.IsTrue(b.IsDirty);

		a.MarkSaved();

		_ = await b.UndoAsync();

		Assert.IsTrue(a.IsDirty);
		Assert.IsFalse(b.IsDirty, "The undo took the second history back to the state it opened in.");
	}

	// The file holds a half of the drag, which neither end of the capture shows.
	[TestMethod]
	[DataRow("commit")]
	[DataRow("commit unchanged")]
	[DataRow("dispose")]
	public async Task ASaveDuringACapture_LosesThePoint_HoweverTheCaptureEnds(string end)
	{
		UndoTestHost host = new();
		UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");

		host.Set("r1/a", "5");
		host.Level.MarkSaved();
		host.Set("r1/a", end == "commit" ? "7" : "-");

		if (end != "dispose")
			Assert.AreEqual(end == "commit" ? UndoCaptureOutcome.Recorded : UndoCaptureOutcome.Unchanged, drag.Commit());

		drag.Dispose();

		Assert.IsTrue(host.Level.IsDirty);

		_ = await host.Level.UndoAsync();
		Assert.IsTrue(host.Level.IsDirty);

		host.Level.MarkSaved();
		Assert.IsFalse(host.Level.IsDirty);
	}

	[TestMethod]
	public void ACapture_BeforeAndAfterASave_KeepsThePoint()
	{
		UndoTestHost host = new();

		host.Capture("drag", "ada", "r1/a").Dispose();
		host.Level.MarkSaved();
		host.Capture("drag", "ada", "r1/a").Dispose();

		Assert.IsFalse(host.Level.IsDirty);
	}

	[TestMethod]
	public async Task GroupCommit_AfterASaveWhileTheGroupHeldEntries_KeepsThatSavedPoint()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		using (tracker.BeginGroup("Batch"))
		{
			history.Record(new RecordingUndoEntry("set 5"));
			history.MarkSaved();
		}

		Assert.IsFalse(history.IsDirty, "The file holds every change of the step.");

		_ = await history.UndoAsync();

		Assert.IsTrue(history.IsDirty, "The file holds the change that the undo took back.");

		_ = await history.RedoAsync();

		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task GroupCommit_AfterASaveThatFollowedABarrierInsideTheGroup_KeepsThatSavedPoint()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		using (tracker.BeginGroup("Batch"))
		{
			history.Record(new RecordingUndoEntry("dropped"));
			history.MarkSaved();
			history.RecordBarrier("permanent delete");
			history.MarkSaved();
			history.Record(new RecordingUndoEntry("kept"));
		}

		_ = await history.UndoAsync();

		Assert.IsFalse(history.IsDirty, "The second save holds the state before the entry that the step kept.");
	}

	// ---- While the entries of a run work, the document is between two states.

	[TestMethod]
	[DataRow("undo")]
	[DataRow("redo")]
	[DataRow("undo here only")]
	[DataRow("revert")]
	public async Task ARunOfASavedHistory_ReportsUnsavedChanges_BeforeItsFirstEntryWorks(string call)
	{
		UndoTracker tracker = new();
		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory tree = tracker.CreateHistory("tree");

		List<string> log = [];
		string Read() => $"{(level.IsDirty ? "dirty" : "clean")} beside {(tree.IsDirty ? "dirty" : "clean")}";

		IUndoEntry entry = UndoEntryFactory.Create("move", () => log.Add($"entry: {Read()}"), () => log.Add($"entry: {Read()}"));
		UndoGroup group = tracker.BeginGroup("G");

		level.Record(entry);

		if (call == "undo here only")
			tree.Record(new RecordingUndoEntry("rest"));

		if (call != "revert")
			group.Dispose();

		if (call == "redo")
			_ = await level.UndoAsync();

		level.MarkSaved();
		tree.MarkSaved();
		log.Clear();

		level.Changed += (_, _) => log.Add($"told: {Read()}");

		UndoResult result = call switch
		{
			"undo" => await level.UndoAsync(),
			"redo" => await level.RedoAsync(),
			"undo here only" => await level.UndoHereOnlyAsync(level.UndoSteps[0]),
			_ => await group.RevertAsync(),
		};

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
		Assert.AreEqual("told: dirty beside clean", log[0]);
		Assert.AreEqual("entry: dirty beside clean", log[1]);
		Assert.AreEqual("dirty beside clean", Read());
	}

	[TestMethod]
	public async Task AnUndoBackToTheSavedPoint_ReportsUnsavedChanges_UntilItsLastEntryEnded()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		List<bool> answers = [];

		using (tracker.BeginGroup("batch"))
		{
			history.Record(new RecordingUndoEntry("first") { OnUndo = () => answers.Add(history.IsDirty) });
			history.Record(new RecordingUndoEntry("second") { OnUndo = () => answers.Add(history.IsDirty) });
		}

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync()).Outcome);
		Assert.AreSequenceEqual([true, true], answers);
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	[DataRow(UndoOutcome.Refused)]
	[DataRow(UndoOutcome.Canceled)]
	public async Task ARunThatItsFirstEntryStops_LeavesASavedHistoryClean_AndSaysSo(UndoOutcome outcome)
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		using CancellationTokenSource cancellation = new();
		List<bool> told = [];

		history.Record(
			new RecordingUndoEntry("move")
			{
				OnUndo = () =>
				{
					Assert.IsTrue(history.IsDirty);

					if (outcome == UndoOutcome.Canceled)
						cancellation.Cancel();

					cancellation.Token.ThrowIfCancellationRequested();
				},
				UndoFailure = new UndoRefusedException(UndoReadiness.Blocked("The view is busy.")),
			}
		);

		history.MarkSaved();
		history.Changed += (_, _) => told.Add(history.IsDirty);

		Assert.AreEqual(outcome, (await history.UndoAsync(cancellation.Token)).Outcome);
		Assert.AreSequenceEqual([true, false], told);
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task ARunThatIsRefusedBeforeItsFirstEntry_ChangesNothingAboutTheSavedState()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		bool wasDirty = false;

		history.Record(new RecordingUndoEntry("move") { UndoReadiness = UndoReadiness.Blocked("The view is busy.") });
		history.MarkSaved();
		history.Changed += (_, _) => wasDirty |= history.IsDirty;

		Assert.AreEqual(UndoOutcome.Refused, (await history.UndoAsync()).Outcome);
		Assert.IsFalse(wasDirty || history.IsDirty);
	}

	[TestMethod]
	public void ASaveAndItsLoss_AreAlreadyVisibleWhenChangedIsRaised()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		history.Record(new RecordingUndoEntry("move"));

		List<bool> seen = [];
		history.Changed += (_, _) => seen.Add(history.IsDirty);

		history.MarkSaved();
		history.MarkUnsaved();

		Assert.AreSequenceEqual([false, true], seen);
	}
}
