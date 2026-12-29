namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoDepthTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public void Record_BeyondTheMaxDepth_DropsTheOldestEntriesAndDisposesThem()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxDepth = 3 });
		RecordingUndoEntry[] entries = [.. Enumerable.Range(0, 5).Select(index => new RecordingUndoEntry($"e{index}"))];

		foreach (RecordingUndoEntry entry in entries)
			history.Record(entry);

		Assert.AreSequenceEqual(["e4", "e3", "e2"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual([1, 1, 0, 0, 0], [.. entries.Select(entry => entry.DisposeCount)]);
	}

	[TestMethod]
	public void Group_CountsAsOneEntryOfTheDepth()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document", new UndoHistoryOptions { MaxDepth = 2 });

		history.Record(new RecordingUndoEntry("older"));

		using (tracker.BeginGroup("Group"))
		{
			history.Record(new RecordingUndoEntry("child 1"));
			history.Record(new RecordingUndoEntry("child 2"));
			history.Record(new RecordingUndoEntry("child 3"));
		}

		Assert.AreSequenceEqual(["Group", "older"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public void MaxDepth_OfAHistoryInUse_DropsTheOldestStepsAtOnce_AndBringsNoneBack()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		RecordingUndoEntry[] entries = [.. Enumerable.Range(0, 5).Select(index => new RecordingUndoEntry($"e{index}"))];
		List<string> events = [];

		foreach (RecordingUndoEntry entry in entries)
			history.Record(entry);

		history.StepChanged += (_, args) => events.Add($"{args.Kind} {args.Step.Description} {args.DropKind}");

		Assert.AreEqual(100, history.MaxDepth);
		history.MaxDepth = 2;

		Assert.AreEqual("e4 | e3", UndoTestHost.Show(history.UndoSteps));
		Assert.AreSequenceEqual(["Dropped e0 LimitReached", "Dropped e1 LimitReached", "Dropped e2 LimitReached"], events);
		Assert.AreSequenceEqual([1, 1, 1, 0, 0], [.. entries.Select(entry => entry.DisposeCount)]);

		history.MaxDepth = 3;
		history.Record(new RecordingUndoEntry("e5"));

		Assert.AreEqual("e5 | e4 | e3", UndoTestHost.Show(history.UndoSteps));
		_ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => history.MaxDepth = 0);
	}

	[TestMethod]
	public void MaxDepth_CountsForEachAuthor_WhenItChanges()
	{
		UndoTestHost host = new();

		_ = host.Write("ada", "r1/a", "1");
		_ = host.Write("grace", "r1/b", "2");
		_ = host.Write("ada", "r1/a", "3");

		host.Level.MaxDepth = 1;
		Assert.AreEqual("3 | 2", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	public async Task MaxDepth_LoweredDuringAnUndo_TakesEffectWhenTheUndoEnds()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		GatedUndoEntry slow = new("slow") { Places = UndoPlaces.Of("d") };

		foreach (string place in (string[])["a", "b", "c"])
			history.Record(new RecordingUndoEntry(place) { Places = UndoPlaces.Of(place) });

		history.Record(slow);
		ValueTask<UndoResult> undo = history.UndoAsync(TestContext.CancellationToken);
		await slow.UndoStarted;

		history.MaxDepth = 1;
		slow.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await undo).Outcome);
		Assert.AreEqual("c", UndoTestHost.Show(history.UndoSteps));
		Assert.AreEqual("slow", UndoTestHost.Show(history.RedoSteps));
	}

	[TestMethod]
	public void MaxDepth_LoweredWhileAnEntryAnswersARecord_KeepsTheRecordAlone()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry newer = new("newer") { MergesWith = _ => false };

		RecordingUndoEntry older = new("older")
		{
			MergesWith = _ =>
			{
				history.MaxDepth = 1;
				return false;
			},
		};

		history.Record(older);
		history.Record(newer);

		Assert.AreEqual("newer", UndoTestHost.Show(history.UndoSteps));
		Assert.AreEqual(1, older.DisposeCount);
		Assert.AreEqual(0, newer.DisposeCount);
	}

	[TestMethod]
	public void MaxEstimatedBytes_DropsTheOldestEntriesBeyondTheBudget()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { MaxEstimatedBytes = 100 });
		RecordingUndoEntry[] entries = [.. Enumerable.Range(0, 4).Select(index => new RecordingUndoEntry($"e{index}") { EstimatedBytes = 40 })];

		foreach (RecordingUndoEntry entry in entries)
			history.Record(entry);

		Assert.AreSequenceEqual(["e3", "e2"], [.. history.UndoSteps.Select(step => step.Description)], "Two entries of 40 bytes fit the budget of 100.");
		Assert.AreSequenceEqual([1, 1, 0, 0], [.. entries.Select(entry => entry.DisposeCount)]);
	}

	// The size is a number of the host, and no number may keep a step or a group from being recorded.
	[TestMethod]
	[DataRow(long.MaxValue, "after")]
	[DataRow(long.MinValue, "after | batch | before")]
	public void ASizeThatNoEntryCanHave_StillRecordsTheGroup(long bytes, string expected)
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level", new UndoHistoryOptions { MaxEstimatedBytes = 100 });

		history.Record(new RecordingUndoEntry("before") { EstimatedBytes = 40 });

		using (tracker.BeginGroup("batch"))
		{
			history.Record(new RecordingUndoEntry("first") { EstimatedBytes = bytes });
			history.Record(new RecordingUndoEntry("second") { EstimatedBytes = bytes });
		}

		history.Record(new RecordingUndoEntry("after") { EstimatedBytes = 40 });

		Assert.AreEqual(expected, UndoTestHost.Show(history.UndoSteps));
	}

	[TestMethod]
	public void MaxEstimatedBytes_KeepsTheNewestEntryEvenWhenItAloneIsLarger()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { MaxEstimatedBytes = 100 });

		history.Record(new RecordingUndoEntry("small") { EstimatedBytes = 10 });
		history.Record(new RecordingUndoEntry("huge") { EstimatedBytes = 5_000 });

		Assert.AreSequenceEqual(["huge"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task MaxEstimatedBytes_KeepsTheNewestEntryWhileItIsUndone()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { MaxEstimatedBytes = 100 });

		history.Record(new RecordingUndoEntry("huge") { EstimatedBytes = 5_000 });

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreSequenceEqual(["huge"], [.. history.RedoSteps.Select(step => step.Description)]);
		Assert.AreEqual(UndoOutcome.Applied, (await history.RedoAsync(TestContext.CancellationToken)).Outcome);
	}

	// The oldest step is the one that changed last, because the group ended after the others.
	[TestMethod]
	public void ALimit_StaysExceeded_WhileTheOldestStepCannotLeaveWithoutTheNewestOne()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxEstimatedBytes = 100 });
		UndoGroup batch = host.Open("batch", "grace");

		_ = host.Write("grace", "r1/a", "begun", batch, bytes: 10);
		_ = host.Write("ada", "r1/a", "typed", bytes: 10);
		_ = host.Write("ada", "r1/b", "beside", bytes: 10);
		_ = host.Write("grace", "r2/a", "ended", batch, bytes: 90);
		batch.Dispose();

		Assert.AreEqual("beside | typed | batch", UndoTestHost.Show(host.Level.UndoSteps), "\"typed\" was made over the begin of the group.");

		_ = host.Write("ada", "r1/b", "newer", bytes: 10);
		Assert.AreEqual("newer | beside | typed", UndoTestHost.Show(host.Level.UndoSteps), "The group can leave now, and nothing goes with it.");
	}

	// A step that leaves takes the changes under it out of an open group, and these take the steps under them along.
	[TestMethod]
	public void ALimit_StaysExceeded_WhileAnOpenGroupTiesTheOldestStepToTheNewestOne()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxEstimatedBytes = 100 });
		UndoGroup batch = host.Open("batch", "grace");
		UndoGroup between = host.Open("between", "linus");

		_ = host.Write("grace", "r1/a", "begun", batch, bytes: 10);
		_ = host.Write("linus", "r1", "wide", between, bytes: 10);
		_ = host.Write("ada", "r1/b", "beside", bytes: 10);
		_ = host.Write("grace", "r2/a", "ended", batch, bytes: 90);
		batch.Dispose();

		Assert.AreEqual("batch | beside", UndoTestHost.Show(host.Level.UndoSteps), "\"wide\" lies under the one and over the other.");

		between.Dispose();
		Assert.AreEqual("beside | between | batch", UndoTestHost.Show(host.Level.UndoSteps));

		_ = host.Write("ada", "r3/a", "newer", bytes: 10);
		Assert.AreEqual("newer | beside | between", UndoTestHost.Show(host.Level.UndoSteps), "The group can leave now, and nothing goes with it.");
	}

	// The capture of an open group began before everything else, so what came before the newest step lies over it too.
	[TestMethod]
	public void ALimit_StaysExceeded_WhileALongCaptureTiesTheOldestStepToTheNewestOne()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 1 });
		UndoGroup batch = host.Open("batch", "grace");

		using UndoCaptureHandle<string[]> slow = host.Level.BeginCapture(host.CreateRequest("slow", "grace", "r1/a") with { Group = batch });

		_ = host.Write("grace", "r1", "between", batch);
		_ = host.Write("ada", "r1/b", "old");

		using UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");

		host.Set("r1/a", "moved");
		Assert.AreEqual(UndoCaptureOutcome.Recorded, slow.Commit());

		host.Set("r1/a", "dropped");
		Assert.AreEqual(UndoCaptureOutcome.Recorded, drag.Commit());

		Assert.AreEqual("drag | old", UndoTestHost.Show(host.Level.UndoSteps), "\"old\" would take \"between\", \"slow\" and \"drag\" along.");
	}

	[TestMethod]
	public void MaxDepth_KeepsTheNewestStepOfTheAuthor_WhenAnOlderOneLiesOverIt()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 1 });
		UndoGroup batch = host.Open("batch", "ada");

		_ = host.Write("ada", "r1/a", "begun", batch);
		_ = host.Write("ada", "r1/a", "typed");
		_ = host.Write("ada", "r2/a", "ended", batch);
		_ = host.Write("grace", "r1/b", "beside");
		batch.Dispose();

		Assert.AreEqual("typed | batch", UndoTestHost.Show(host.Level.ForAuthor("ada").UndoSteps));

		_ = host.Write("grace", "r1/b", "again");
		Assert.AreEqual("again", UndoTestHost.Show(host.Level.ForAuthor("grace").UndoSteps), "The other author keeps to the limit.");

		_ = host.Write("ada", "r1/b", "newer");
		Assert.AreEqual("newer", UndoTestHost.Show(host.Level.ForAuthor("ada").UndoSteps));
	}

	// No limit counts while an undo runs, so the author can have too many steps under the newest one of another author.
	[TestMethod]
	public void MaxDepth_KeepsTheNewestStepOfAnotherAuthor_WhenAnOlderOneLiesOverIt()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 1 });
		UndoGroup batch = host.Open("batch", "grace");

		_ = host.Write("grace", "r1/a", "begun", batch);
		_ = host.Write("ada", "r1/a", "over");
		_ = host.Write("linus", "r1/b", "undone", onCheck: () => host.InOwnFlow(WriteOnAndEndTheBatch));

		Assert.IsTrue(host.Level.ForAuthor("linus").UndoAsync(TestContext.CancellationToken).IsCompletedSuccessfully);
		Assert.AreEqual("typed | over | batch", UndoTestHost.Show(host.Level.UndoSteps));

		_ = host.Write("linus", "r1/b", "newest");
		Assert.AreEqual("newest | typed", UndoTestHost.Show(host.Level.UndoSteps));

		bool WriteOnAndEndTheBatch()
		{
			_ = host.Write("ada", "r2/a", "typed");
			host.Level.Record(new RecordingUndoEntry("ended") { Author = "grace", Places = UndoPlaces.Of("r3") }, batch);
			batch.Dispose();

			return true;
		}
	}

	// The long groups changed last, and later steps keep both from being undone, so the undo takes an older step next.
	[TestMethod]
	public async Task MaxDepth_KeepsTheStepThatAnUndoTakesNext_WhenLongGroupsEndedAfterIt()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 2 });
		(UndoGroup first, UndoGroup second) = (host.Open("first", "ada"), host.Open("second", "ada"));

		_ = host.Write("ada", "r1/a", "begun", first);
		_ = host.Write("ada", "r1/b", "begun", second);
		_ = host.Write("grace", "r1/a", "over");
		_ = host.Write("grace", "r1/b", "over");
		_ = host.Write("ada", "r2/a", "next");

		_ = host.Write("ada", "r3/a", "ended", first);
		first.Dispose();

		UndoStep? next = host.Level.NextUndo;
		_ = host.Write("ada", "r4/a", "ended", second);
		second.Dispose();

		Assert.AreEqual("next", next?.Description);
		Assert.AreSame(next, host.Level.NextUndo);
		Assert.AreSame(next, host.Level.ForAuthor("ada").NextUndo);
		Assert.AreEqual("next | second", UndoTestHost.Show(host.Level.ForAuthor("ada").UndoSteps), "The other group lies under all of them.");

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync(TestContext.CancellationToken)).Outcome);
		_ = host.Write("ada", "r2/a", "newer");

		Assert.AreEqual("newer", host.Level.NextUndo?.Description);
	}

	// The same for the undo of one author, beside a later step of another one that the undo of the history takes next.
	[TestMethod]
	public void MaxDepth_KeepsTheStepThatTheUndoOfTheAuthorTakesNext()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 1 });
		UndoGroup batch = host.Open("batch", "ada");

		_ = host.Write("ada", "r1/a", "begun", batch);
		_ = host.Write("grace", "r1/a", "over");
		_ = host.Write("ada", "r2/a", "next");
		_ = host.Write("linus", "r1/b", "beside");
		_ = host.Write("ada", "r3/a", "ended", batch);
		batch.Dispose();

		Assert.AreEqual("next | batch", UndoTestHost.Show(host.Level.ForAuthor("ada").UndoSteps));
	}

	[TestMethod]
	public void MaxDepth_DropsTheOldestStep_WhenOnlyAnotherOneLiesOverTheNewest()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 2 });
		_ = host.Write("ada", "r1/b", "oldest");

		UndoGroup batch = host.Open("batch", "ada");

		_ = host.Write("ada", "r1/a", "begun", batch);
		_ = host.Write("ada", "r1/a", "typed");
		_ = host.Write("ada", "r2/a", "ended", batch);
		batch.Dispose();

		Assert.AreEqual("typed | batch", UndoTestHost.Show(host.Level.UndoSteps));
	}

	// The step of both is the oldest one of grace, and ada is back at the limit without it.
	/// <summary>
	/// The long group ended last and lies under the short step, so dropping the short one first would take both.
	/// </summary>
	[TestMethod]
	[DataRow(2, null)]
	[DataRow(10, 3)]
	public void ALimit_DropsTheStepThatRepeatedUndosComeToLast(int maxDepth, int? maxBytes)
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = maxDepth, MaxEstimatedBytes = maxBytes ?? long.MaxValue });
		UndoGroup group = host.Open("long", "ada");

		_ = host.Write("ada", "r1/a", "1", group, bytes: 1);
		_ = host.Write("ada", "r1/a", "short", bytes: 1);
		_ = host.Write("ada", "r1/b", "2", group, bytes: 1);

		group.Dispose();
		Assert.AreEqual("short | long", UndoTestHost.Show(host.Level.UndoSteps));

		_ = host.Write("ada", "r2/a", "newest", bytes: 1);
		Assert.AreEqual("newest | short", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	public void MaxDepth_OfAStepOfTwoAuthors_DropsNoOlderStepOfOneOfThem()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 1 });
		(UndoGroup first, UndoGroup second) = (host.Open("first", "ada"), host.Open("second", "grace"));

		_ = host.Write("ada", "r1/a", "old");
		_ = host.Write("grace", "r1/b", "begun", second);

		foreach ((string author, UndoGroup group) in (ReadOnlySpan<(string, UndoGroup)>)[("ada", first), ("grace", second), ("ada", first)])
			host.Tree.Record(new RecordingUndoEntry("moved") { Author = author }, group);

		first.Dispose();
		_ = host.Write("grace", "r2/a", "new");
		second.Dispose();

		Assert.AreEqual("new | old", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.IsEmpty(host.Tree.UndoSteps);
	}

	// While an entry is asked to merge, the steps of the history stay, so the budget counts only at the end of that.
	[TestMethod]
	public void MaxEstimatedBytes_KeepsTheRedoOfTheNewestStep_WithTheStepsThatItNeeds()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxEstimatedBytes = 100 });

		_ = host.Write("grace", "r1/a", "first", bytes: 50);

		host.Level.Record(
			new RecordingUndoEntry("older")
			{
				Author = "ada",
				Places = UndoPlaces.Of("r2/a"),

				MergesWith = _ => host.InOwnFlow(() =>
				{
					_ = host.Write("grace", "r1/a", "second", bytes: 60);

					Assert.IsTrue(host.Level.ForAuthor("grace").UndoAsync().IsCompleted);
					Assert.IsTrue(host.Level.ForAuthor("grace").UndoAsync().IsCompleted);

					return false;
				}),
			}
		);

		host.Level.Record(new RecordingUndoEntry("newer") { Author = "ada", Places = UndoPlaces.Of("r2/a") });

		Assert.AreEqual("newer | older", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.AreEqual("first | second", UndoTestHost.Show(host.Level.RedoSteps));
	}

	[TestMethod]
	public void MaxEstimatedBytes_KeepsTheNewestDoneStep_BesideANewerOneThatIsUndone()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxEstimatedBytes = 100 });

		host.Level.Record(
			new RecordingUndoEntry("older")
			{
				Author = "ada",
				Places = UndoPlaces.Of("r2/a"),

				MergesWith = _ => host.InOwnFlow(() =>
				{
					_ = host.Write("grace", "r1/a", "undone", bytes: 60);
					Assert.IsTrue(host.Level.ForAuthor("grace").UndoAsync().IsCompleted);

					return false;
				}),
			}
		);

		host.Level.Record(new RecordingUndoEntry("newer") { Author = "ada", Places = UndoPlaces.Of("r2/a"), EstimatedBytes = 50 });

		Assert.AreEqual("newer", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.AreEqual("undone", UndoTestHost.Show(host.Level.RedoSteps));
	}

	// A record at a full limit asks every step whether it lies over the oldest one, so the question itself makes no garbage.
	[TestMethod]
	public void ARecordAtAFullLimit_TakesTheSameMemoryAtEveryDepth()
	{
		long small = MeasureRecordAtTheLimit(depth: 100);
		long large = MeasureRecordAtTheLimit(depth: 2_000);

		Assert.IsLessThan(small + 2_000, large, $"A record allocated {small:N0} bytes at a depth of 100 and {large:N0} bytes at 2,000.");
	}

	private static long MeasureRecordAtTheLimit(int depth)
	{
		const int Records = 20;

		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxDepth = depth });
		RecordingUndoEntry[] entries = [.. Enumerable.Range(0, depth + (2 * Records)).Select(index => new RecordingUndoEntry("e") { Places = UndoPlaces.Of($"p{index}") })];

		foreach (RecordingUndoEntry entry in entries.AsSpan(..^Records))
			history.Record(entry);

		long before = GC.GetAllocatedBytesForCurrentThread();

		foreach (RecordingUndoEntry entry in entries.AsSpan(^Records..))
			history.Record(entry);

		return (GC.GetAllocatedBytesForCurrentThread() - before) / Records;
	}

	[TestMethod]
	public void Options_RejectInvalidValues()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new UndoHistoryOptions { MaxDepth = 0 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new UndoHistoryOptions { MaxEstimatedBytes = 0 });
		Assert.AreEqual(100, UndoHistoryOptions.Default.MaxDepth);
		Assert.IsNull(UndoHistoryOptions.Default.MaxEstimatedBytes);
		Assert.IsNull(UndoHistoryOptions.Default.Dispatcher);
		Assert.IsNull(UndoTrackerOptions.Default.KeyComparer);
	}

	[TestMethod]
	public void Disposal_HappensWhenAnEntryIsEvicted()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxDepth = 1 });
		RecordingUndoEntry evicted = new("evicted");

		history.Record(evicted);
		history.Record(new RecordingUndoEntry("newer"));

		Assert.AreEqual(1, evicted.DisposeCount);
	}

	[TestMethod]
	public void Disposal_HappensWhenABarrierClearsTheLists()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("entry");

		history.Record(entry);
		history.RecordBarrier("a permanent delete");

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public async Task Disposal_HappensWhenARecordClearsTheRedoListThatHeldTheEntry()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("entry");

		history.Record(entry);
		_ = await history.UndoAsync();

		Assert.AreEqual(0, entry.DisposeCount, "An undone entry waits on the redo list.");

		history.Record(new RecordingUndoEntry("next"));

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public async Task Disposal_HappensWhenAFailureDropsTheEntry()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("entry") { UndoFailure = new IOException("disk") };

		history.Record(entry);
		_ = await history.UndoAsync();

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public async Task Disposal_HappensWhenAnObsoleteAnswerDropsTheEntry()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("entry") { UndoReadiness = UndoReadiness.Obsolete("gone") };

		history.Record(entry);
		_ = await history.UndoAsync();

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public void Disposal_HappensWhenTheNewestEntryAbsorbsTheOneRecordedNext()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry absorbed = new("absorbed");

		history.Record(new RecordingUndoEntry("newest") { MergesWith = _ => true });
		history.Record(absorbed);

		Assert.AreEqual(1, absorbed.DisposeCount);
	}

	[TestMethod]
	public async Task Disposal_HappensWhenTheUndoOfAnEntryHasNoRedo()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("creation") { CanRedo = false };

		history.Record(entry);
		_ = await history.UndoAsync();

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public void Disposal_HappensWhenTheHistoryIsRemoved()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		RecordingUndoEntry entry = new("entry");

		history.Record(entry);
		tracker.RemoveHistory("document");

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public void Disposal_HappensWhenTheHistoryIsCleared_AndOnceOnly()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("entry");

		history.Record(entry);

		history.Clear();
		history.Clear();

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public void Disposal_OfAFaultingEntry_IsReportedAndDoesNotKeepTheOthersFromBeingDisposed()
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("document");
		RecordingUndoEntry after = new("after");

		history.Record(new ThrowingDisposalEntry());
		history.Record(after);

		history.Clear();

		Assert.AreEqual(1, after.DisposeCount);
		Assert.HasCount(1, faults);
	}

	[TestMethod]
	public async Task ABarrier_IsStillNamedAfterTheDepthDroppedAStepOverAnOlderOne()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 1 });

		host.Level.RecordBarrier("import");
		_ = host.Write("bob", "r2/a", "of bob");
		_ = host.Write("ada", "r1/a", "first");
		_ = host.Write("ada", "r1/b", "second");

		Assert.AreEqual("second | of bob", UndoTestHost.Show(host.Level.UndoSteps));

		_ = await host.Level.UndoAsync(TestContext.CancellationToken);
		_ = await host.Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("import", host.Level.BarrierDescription);
	}

	[TestMethod]
	public async Task TheByteBudget_TakesTheUndoneStepThatIsDoneAgainLast()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxEstimatedBytes = 100 });

		_ = host.Write("ada", "r1/a", "first", bytes: 60);
		_ = host.Write("ada", "r1/b", "second", bytes: 30);
		_ = await host.Level.UndoAsync(TestContext.CancellationToken);
		_ = await host.Level.UndoAsync(TestContext.CancellationToken);

		_ = host.Write("bob", "r2/a", "of bob", bytes: 20);

		Assert.AreEqual("of bob", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.AreEqual("second", UndoTestHost.Show(host.Level.RedoSteps));
	}

	// The group ended last, so the step under its last change is older than it and still the next one of ada.
	[TestMethod]
	public async Task TheByteBudget_KeepsTheStepThatWasJustUndone_UntilTheNextRecord()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxEstimatedBytes = 100 });
		UndoGroup group = host.Open("group", "agent");

		_ = host.Write("agent", "r1/a", "1", group, bytes: 50);
		_ = host.Write("ada", "r1/a", "2", bytes: 5);
		_ = host.Write("ada", "r2/a", "3", bytes: 5);
		_ = host.Write("agent", "r1/b", "4", group, bytes: 50);
		group.Dispose();

		UndoAuthorHistory ada = host.Level.ForAuthor("ada");

		foreach (string step in (string[])["3", "2"])
		{
			Assert.AreEqual(step, (await ada.UndoAsync(TestContext.CancellationToken)).Description);
			Assert.AreEqual(step, UndoTestHost.Show(ada.RedoSteps.Take(1)));
		}

		Assert.AreEqual("2", (await ada.RedoAsync(TestContext.CancellationToken)).Description);
		Assert.AreEqual("3", (await ada.RedoAsync(TestContext.CancellationToken)).Description);

		_ = await ada.UndoAsync(TestContext.CancellationToken);
		_ = host.Write("bob", "r1/b", "5", bytes: 1);

		Assert.IsLessThanOrEqualTo(100, host.Level.List.Bytes);
	}

	[TestMethod]
	public async Task TheByteBudget_KeepsTheStepThatWasJustUndone_AfterAGroupThatLeftAtItsCommit()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxEstimatedBytes = 100 });
		UndoGroup group = host.Open("group", "agent");

		_ = host.Write("agent", "r1/a", "1", group, bytes: 50);
		_ = host.Write("ada", "r1/a", "2", bytes: 60);
		_ = host.Write("agent", "r1/b", "3", group, bytes: 50);
		group.Dispose();

		Assert.IsGreaterThan(100, host.Level.List.Bytes);

		UndoGroup broken = host.Open("broken", "agent");

		_ = host.Write("agent", "palette", "4", broken, bytes: 1);
		_ = host.Write("agent", "tiles", "5", broken, bytes: 1);
		host.Level.RecordBarrier("reload", UndoPlaces.Of("tiles"));
		broken.Dispose();

		// It left again, so nothing came to the history for which another step makes room.
		Assert.AreEqual("2 | group", UndoTestHost.Show(host.Level.UndoSteps));

		UndoAuthorHistory ada = host.Level.ForAuthor("ada");

		Assert.AreEqual("2", (await ada.UndoAsync(TestContext.CancellationToken)).Description);
		Assert.AreEqual("2", UndoTestHost.Show(ada.RedoSteps));
		Assert.AreEqual("2", (await ada.RedoAsync(TestContext.CancellationToken)).Description);
		Assert.AreEqual("2", host["r1/a"]);
	}

	[TestMethod]
	public async Task TheDepth_CountsWhatCameDuringARun_AlsoWhereTheRunLeftNothingOfItsStep()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 1 });
		UndoGroup group = host.Open("group", "ada");

		bool isFirstCheck = true;

		_ = host.Write("ada", "r1/a", "1", group, onCheck: () =>
		{
			if (isFirstCheck)
			{
				_ = host.InOwnFlow(() => host.Write("ada", "r2/a", "2", history: host.Tree));
				_ = host.InOwnFlow(() => host.Write("ada", "r2/a", "3", history: host.Tree));
			}

			isFirstCheck = false;
		});

		host.Tree.Record(new RecordingUndoEntry("gone") { Places = UndoPlaces.Of("textures"), UndoReadiness = UndoReadiness.Obsolete("It is gone.") }, group);
		group.Dispose();

		Assert.AreEqual(UndoOutcome.Incomplete, (await host.Level.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("group", UndoTestHost.Show(host.Level.RedoSteps));
		Assert.AreEqual("3", UndoTestHost.Show(host.Tree.UndoSteps));
	}

	[TestMethod]
	public async Task TheDepth_KeepsTheStepThatWasJustDoneAgain_UntilTheNextRecord()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 1 });

		bool isFirstCheck = true;

		// A record before the first entry is under the undo, so the redo stays.
		_ = host.Write("ada", "r1/a", "1", onCheck: () =>
		{
			if (isFirstCheck)
				_ = host.InOwnFlow(() => host.Write("ada", "r1/b", "2"));

			isFirstCheck = false;
		});

		_ = await host.Level.UndoAsync(TestContext.CancellationToken);
		UndoStep undone = host.Level.RedoSteps.Single();

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.RedoAsync(undone, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("2 | 1", UndoTestHost.Show(host.Level.UndoSteps));

		_ = host.Write("ada", "r2/a", "3");
		Assert.AreEqual("3", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	public async Task TheDepth_DropsNoStepWhileAPartOfItIsUndoneAlone()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 1 });
		string? during = null;

		void RecordBeside()
		{
			_ = host.InOwnFlow(() => host.Write("ada", "r1/b", "of ada"));
			_ = host.InOwnFlow(() => host.Write("bob", "r2/a", "of bob"));
			during = UndoTestHost.Show(host.Level.UndoSteps);
		}

		using (host.Tracker.BeginGroup("group", "ada"))
		{
			_ = host.Write(null, "r1/a", "in level", onUndo: RecordBeside);
			_ = host.Write(null, "r1/b", "in tree", history: host.Tree);
		}

		UndoResult result = await host.Level.UndoHereOnlyAsync(host.Level.NextUndo!, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreEqual("of bob | of ada | group", during);
	}

	private sealed class ThrowingDisposalEntry : IUndoEntry, IDisposable
	{
		public string Description => "faulting";

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public void Dispose() => throw new InvalidOperationException("The disposal failed.");
	}
}
