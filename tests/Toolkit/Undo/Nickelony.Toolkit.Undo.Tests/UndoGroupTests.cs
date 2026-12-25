namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoGroupTests
{
	[TestMethod]
	public async Task Group_CollectsTheEntriesOfOneActionAsOneStep()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		List<string> log = [];

		using (tracker.BeginGroup("Rename symbol"))
		{
			history.Record(new RecordingUndoEntry("first", log));
			history.Record(new RecordingUndoEntry("second", log));

			Assert.IsFalse(history.CanUndo, "An open group commits when it is disposed.");
		}

		Assert.AreSequenceEqual(["Rename symbol"], [.. history.UndoSteps.Select(step => step.Description)]);

		log.Clear();
		UndoResult undo = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreEqual("Rename symbol", undo.Description);

		Assert.AreSequenceEqual(["check-undo second", "check-undo first", "undo second", "undo first"], log);

		log.Clear();
		_ = await history.RedoAsync();

		Assert.AreSequenceEqual(["check-redo first", "check-redo second", "redo first", "redo second"], log);
	}

	[TestMethod]
	public async Task Group_OfTheGuideExample_UndoesTheMuteInOneStepUnderTheNameOfTheGroup()
	{
		UndoTracker tracker = new();
		UndoHistory level = tracker.CreateHistory("level");

		int volume = 3;

		using (tracker.BeginGroup("Mute"))
		{
			int before = volume;
			volume = 0;

			level.Record(UndoEntryFactory.Create("Set volume", () => volume = before, () => volume = 0));
		}

		UndoResult undo = await level.UndoAsync();

		Assert.AreEqual(3, volume);
		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreEqual("Mute", level.NextRedo?.Description);
	}

	[TestMethod]
	public async Task BeginGroup_Nested_JoinsTheOpenGroupAndItsDisposalDoesNothing()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		using (UndoGroup outer = tracker.BeginGroup("Outer"))
		{
			using (UndoGroup inner = tracker.BeginGroup("Inner"))
			{
				Assert.AreNotSame(outer, inner);
				Assert.AreEqual("Outer", inner.Description, "Only the outermost call names the step.");

				history.Record(new RecordingUndoEntry("a"));
			}

			Assert.IsFalse(outer.IsClosed);
			Assert.IsFalse(history.CanUndo, "The disposal of the nested handle did not commit the group.");

			history.Record(new RecordingUndoEntry("b"));
		}

		Assert.AreSequenceEqual(["Outer"], [.. history.UndoSteps.Select(step => step.Description)]);

		_ = await history.UndoAsync();

		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public void Group_WithNoEntry_AddsNothing()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		int raised = 0;

		history.Changed += (_, _) => raised++;

		tracker.BeginGroup("Nothing").Dispose();

		Assert.IsFalse(history.CanUndo);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void Group_WithOneEntry_IsThatEntryUnderTheNameOfTheGroup()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		using (tracker.BeginGroup("Rename"))
			history.Record(new RecordingUndoEntry("rename file"));

		Assert.AreSequenceEqual(["Rename"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public void Group_IsClosedAfterItsDisposal()
	{
		UndoTracker tracker = new();
		UndoGroup group = tracker.BeginGroup("Step");

		Assert.IsFalse(group.IsClosed);

		group.Dispose();
		group.Dispose();

		Assert.IsTrue(group.IsClosed);
	}

	[TestMethod]
	public void CurrentGroup_IsTheInnermostGroupOfTheFlowThatIsStillOpen()
	{
		UndoTracker tracker = new();
		Assert.IsNull(tracker.CurrentGroup);

		using (UndoGroup outer = tracker.BeginGroup("Outer"))
		{
			Assert.AreSame(outer, tracker.CurrentGroup);

			using (UndoGroup inner = tracker.BeginGroup("Inner"))
				Assert.AreSame(inner, tracker.CurrentGroup);

			Assert.AreSame(outer, tracker.CurrentGroup);
		}

		Assert.IsNull(tracker.CurrentGroup);
	}

	[TestMethod]
	public void Record_IntoAClosedGroup_RecordsTheEntryOnItsOwn()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		UndoGroup group = tracker.BeginGroup("Step");
		history.Record(new RecordingUndoEntry("inside"));
		group.Dispose();

		history.Record(new RecordingUndoEntry("late"), group);

		Assert.AreSequenceEqual(["late", "Step"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task Record_IntoAClosedNestedGroup_JoinsTheOuterOneWhileItIsOpen()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		RecordingUndoEntry late = new("late");

		using (tracker.BeginGroup("Step"))
		{
			UndoGroup nested = tracker.BeginGroup("Nested");
			nested.Dispose();

			Task recorder;

			// A recorder that the ambient group does not reach names the one that it was given.
			using (ExecutionContext.SuppressFlow())
			{
				recorder = Task.Run(() =>
				{
					history.Record(new RecordingUndoEntry("first"), nested);
					tracker.RecordSpanning(late, [history], nested);

					Assert.IsTrue(history.TryAmendNewest(late, static () => { }, nested), "The entry is the last one of the outer group.");
				});
			}

			await recorder;
			Assert.IsEmpty(history.UndoSteps);
		}

		Assert.AreSequenceEqual(["Step"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task Group_Disposed_CommitsWhateverHappenedInside()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		try
		{
			using (tracker.BeginGroup("Failing step"))
			{
				history.Record(new RecordingUndoEntry("changed before the failure"));
				throw new InvalidOperationException("The handler failed.");
			}
		}
		catch (InvalidOperationException)
		{
			// The group committed what it collected, which is the point of the test.
		}

		Assert.AreSequenceEqual(["Failing step"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync()).Outcome);
	}

	[TestMethod]
	public async Task BeginGroup_ReachesTheRecordersOfTheFlow_ThroughAwaitsAndPoolThreads()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		using (tracker.BeginGroup("Async step"))
		{
			await Task.Yield();
			await Task.Run(() => history.Record(new RecordingUndoEntry("on a pool thread")));

			history.Record(new RecordingUndoEntry("after the awaits"));
		}

		Assert.AreSequenceEqual(["Async step"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task Record_InAFlowThatSuppressedTheContext_NeedsTheGroupFromTheCaller()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		using (tracker.BeginGroup("Step"))
		{
			await RecordWithoutTheContextAsync(history, new RecordingUndoEntry("alone"), group: null);
			Assert.IsTrue(history.CanUndo, "Without the group the entry went onto the list at once.");
		}

		Assert.AreSequenceEqual(["alone"], [.. history.UndoSteps.Select(step => step.Description)]);
		history.Clear();

		using (UndoGroup group = tracker.BeginGroup("Step"))
			await RecordWithoutTheContextAsync(history, new RecordingUndoEntry("joined"), group);

		Assert.AreSequenceEqual(["Step"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task Record_FromWorkQueuedBeforeTheGroupOpened_RecordsOnItsOwn()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		TaskCompletionSource open = new(TaskCreationOptions.RunContinuationsAsynchronously);

		var earlier = Task.Run(async () =>
		{
			await open.Task;
			history.Record(new RecordingUndoEntry("debounced"));
		});

		using (tracker.BeginGroup("Step"))
		{
			open.SetResult();
			await earlier;

			history.Record(new RecordingUndoEntry("inside"));
		}

		Assert.AreSequenceEqual(["Step", "debounced"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public void Record_InAFrameThatInheritsTheGroup_JoinsIt()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		using (tracker.BeginGroup("Step"))
		{
			ExecutionContext frame = ExecutionContext.Capture()!;
			ExecutionContext.Run(frame, _ => history.Record(new RecordingUndoEntry("in a nested frame")), null);
		}

		Assert.AreSequenceEqual(["Step"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	private static Task RecordWithoutTheContextAsync(UndoHistory history, IUndoEntry entry, UndoGroup? group)
	{
		Task recording;

		using (ExecutionContext.SuppressFlow())
			recording = Task.Run(() => history.Record(entry, group));

		return recording;
	}

	[TestMethod]
	public void Record_AfterTheGroupWasDisposedInAnotherFlow_CountsTheClosedGroupAsNone()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		UndoGroup group = tracker.BeginGroup("Step");

		// The disposal runs in another flow, where clearing the slot cannot reach the slot of this one.
		Task.Run(group.Dispose).GetAwaiter().GetResult();

		history.Record(new RecordingUndoEntry("after"));

		Assert.AreSequenceEqual(["after"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public void BeginGroup_AfterTheOuterGroupClosed_OpensANewGroup()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		using (tracker.BeginGroup("First"))
			history.Record(new RecordingUndoEntry("a"));

		using (tracker.BeginGroup("Second"))
			history.Record(new RecordingUndoEntry("b"));

		Assert.AreSequenceEqual(["Second", "First"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task Group_OverSeveralHistories_IsOneSpanningEntry()
	{
		UndoTracker tracker = new();

		UndoHistory first = tracker.CreateHistory("a.lua");
		UndoHistory second = tracker.CreateHistory("b.lua");

		List<string> log = [];

		using (tracker.BeginGroup("Rename symbol"))
		{
			first.Record(new RecordingUndoEntry("change a", log));
			second.Record(new RecordingUndoEntry("change b", log));
		}

		Assert.AreSequenceEqual(["Rename symbol"], [.. first.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Rename symbol"], [.. second.UndoSteps.Select(step => step.Description)]);

		UndoResult result = await first.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.IsFalse(first.CanUndo);
		Assert.IsFalse(second.CanUndo, "One run takes the entry off every history it sits on.");
		Assert.IsTrue(first.CanRedo);
		Assert.IsTrue(second.CanRedo);

		Assert.AreSequenceEqual(["undo change b", "undo change a"], [.. log.Where(line => line.StartsWith("undo ", StringComparison.Ordinal))]);
	}

	[TestMethod]
	public async Task Group_BoundToARun_AddsNoStepOfItsOwn()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		RecordingUndoEntry entry = new("playback");

		entry.OnUndo = () =>
		{
			using (tracker.BeginGroup("A recorder inside the playback"))
				history.Record(new RecordingUndoEntry("engine group"));

			history.Record(new RecordingUndoEntry("another"));
		};

		history.Record(entry);
		_ = await history.UndoAsync();

		Assert.IsFalse(history.CanUndo, "What the playback of an entry records belongs to that entry.");
		Assert.AreSequenceEqual(["playback"], [.. history.RedoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task RunningEntry_IsTheEntryThatTheRunMovesWhileItRunsAndNullInEveryFlowAfterwards()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		IUndoEntry? seen = null;
		Task<IUndoEntry?>? forked = null;

		RecordingUndoEntry entry = new("playback");

		entry.OnUndo = () =>
		{
			seen = tracker.RunningEntry;

			forked = Task.Run(async () =>
			{
				await gate.Task;
				return tracker.RunningEntry;
			});
		};

		history.Record(entry);

		Assert.IsNull(tracker.RunningEntry);

		_ = await history.UndoAsync();

		Assert.AreSame(entry, seen);
		Assert.IsNull(tracker.RunningEntry);

		gate.SetResult();

		Assert.IsNull(await forked!, "A flow that the run forked and that outlived it is no longer the run.");
	}

	[TestMethod]
	public void RecordBarrier_InsideAnOpenGroup_DropsTheChildrenOfThatHistoryOnly()
	{
		UndoTracker tracker = new();

		UndoHistory first = tracker.CreateHistory("a.lua");
		UndoHistory second = tracker.CreateHistory("b.lua");

		RecordingUndoEntry before = new("before the barrier");
		RecordingUndoEntry afterBarrier = new("after the barrier");
		RecordingUndoEntry other = new("other history");

		using (tracker.BeginGroup("Step"))
		{
			first.Record(before);
			second.Record(other);

			first.RecordBarrier("a permanent delete");

			first.Record(afterBarrier);
		}

		Assert.AreEqual(1, before.DisposeCount, "The barrier ended the history, and the child went with it.");
		Assert.AreEqual(0, afterBarrier.DisposeCount);
		Assert.AreEqual(0, other.DisposeCount);

		Assert.AreSequenceEqual(["Step"], [.. first.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Step"], [.. second.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public void RecordBarrier_InsideAnOpenGroup_LeavesNothingWhenEveryChildWasDropped()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		RecordingUndoEntry entry = new("before");

		using (tracker.BeginGroup("Step"))
		{
			history.Record(entry);
			history.RecordBarrier("a permanent delete");
		}

		Assert.AreEqual(1, entry.DisposeCount);
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public void BeginGroup_RejectsAnEmptyDescription()
	{
		UndoTracker tracker = new();
		Assert.ThrowsExactly<ArgumentException>(() => tracker.BeginGroup(""));
	}

	[TestMethod]
	public void Record_IntoAGroupOfAnotherTracker_Throws()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		using UndoGroup foreign = new UndoTracker().BeginGroup("Step");

		Assert.ThrowsExactly<ArgumentException>(() => history.Record(new RecordingUndoEntry("a"), foreign));
	}

	[TestMethod]
	[DataRow(false, "two")]
	[DataRow(true, "")]
	public async Task AnOpenGroup_OfWhichAHistoryIsRemoved_KeepsWhatItDoesAfterward_UnlessThatIsThere(bool recordsThere, string undone)
	{
		UndoTracker tracker = new();
		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory tree = tracker.CreateHistory("tree");
		List<string> log = [];

		using (tracker.BeginGroup("Work"))
		{
			tree.Record(new RecordingUndoEntry("one"));
			tracker.RemoveHistory("tree");
			level.Record(UndoEntryFactory.Create("two", () => log.Add("two"), () => { }));

			if (recordsThere)
				tree.Record(new RecordingUndoEntry("three"));
		}

		_ = await level.UndoAsync();
		Assert.AreEqual(undone, string.Join(", ", log));
	}

	[TestMethod]
	public void AGroupThatNobodyEnds_KeepsASaveOut_UntilItsHistoryIsRemoved()
	{
		UndoTracker tracker = new();
		UndoHistory lost = tracker.CreateHistory("level");

		Task.Run(() => Assert.IsTrue(lost.TryBeginGroup("lost", UndoPlaces.Everything, out _, out _))).GetAwaiter().GetResult();

		Assert.IsFalse(lost.TryBeginSave("Save", out _, out UndoStep? holder));
		Assert.AreEqual("lost", holder?.Description);

		tracker.RemoveHistory("level");

		Assert.IsTrue(tracker.CreateHistory("level").TryBeginSave("Save", out UndoSaveHandle? save, out _));
		save.Dispose();
	}

	[TestMethod]
	[DataRow(true, false)]
	[DataRow(false, true)]
	public async Task AGroup_HasNoRedoWhenOneOfItsEntriesHasNone(bool firstHasRedo, bool secondHasRedo)
	{
		UndoTestHost host = new();

		using (host.Tracker.BeginGroup("group"))
		{
			_ = host.Write(null, "r1/a", "first", hasRedo: firstHasRedo);
			_ = host.Write(null, "r1/b", "second", hasRedo: secondHasRedo);
		}

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync()).Outcome);
		Assert.IsFalse(host.Level.CanRedo);
	}
}
