namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoMergeTests
{
	[TestMethod]
	public async Task Record_OfAnEntryThatTheNewestAbsorbs_PushesNothingAndDisposesTheNewerEntry()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		RecordingUndoEntry typing = new("Typing") { MergesWith = newer => newer.Description == "Typing" };
		RecordingUndoEntry more = new("Typing");

		history.Record(typing);
		history.Record(more);

		Assert.HasCount(1, history.UndoSteps.Select(step => step.Description));
		Assert.AreEqual(1, more.DisposeCount);
		Assert.AreEqual(0, typing.DisposeCount);

		_ = await history.UndoAsync();

		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task AnEntryThatNamesWhatItTookIn_NamesItsStep()
	{
		List<string> told = [];
		UndoHistory history = new UndoTracker().CreateHistory("level");
		RecordingUndoEntry? move = null;

		move = new RecordingUndoEntry("Move 1 object")
		{
			MergesWith = _ =>
			{
				move!.Description = "Move 2 objects";
				return true;
			},
		};

		history.StepChanged += (_, args) => told.Add($"{args.Kind} {args.Step.Description}");

		history.Record(move);
		UndoStep step = history.UndoSteps[0];

		history.Record(new RecordingUndoEntry("Move 1 object"));

		Assert.AreEqual("Move 2 objects", step.Description);
		Assert.AreSame(step, history.NextUndo);
		Assert.AreSequenceEqual(["Recorded Move 1 object", "Extended Move 2 objects"], told);

		Assert.IsTrue(history.TryAmendNewest(move, () => move.Description = "Move 3 objects"));
		Assert.AreEqual("Move 3 objects", step.Description);
		Assert.AreEqual("Move 3 objects", (await history.UndoAsync()).Description);
	}

	[TestMethod]
	public void AnAmendedEntryOfAGroup_LeavesTheGroupItsName()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		RecordingUndoEntry move = new("Move 1 object");

		using (tracker.BeginGroup("Tidy up"))
		{
			history.Record(move);
			Assert.IsTrue(history.TryAmendNewest(move, () => move.Description = "Move 2 objects"));
		}

		Assert.IsTrue(history.TryAmendNewest(move, () => move.Description = "Move 3 objects"));
		Assert.AreEqual("Tidy up", UndoTestHost.Show(history.UndoSteps));
	}

	[TestMethod]
	public void ADescriptionThatThrowsAfterAMerge_LeavesTheOneBefore()
	{
		List<Exception> faults = [];
		UndoHistory history = new UndoTracker(reportFault: faults.Add).CreateHistory("level");
		bool isMerged = false;

		history.Record(new NamingEntry(() => isMerged ? throw new InvalidOperationException("The name is gone.") : "Move", () => isMerged = true));
		history.Record(new RecordingUndoEntry("Move again"));

		Assert.AreEqual("Move", UndoTestHost.Show(history.UndoSteps));
		Assert.HasCount(1, faults);
	}

	[TestMethod]
	public void Record_OfAnEntryThatTheNewestRefuses_PushesIt()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("Typing") { MergesWith = _ => false });
		history.Record(new RecordingUndoEntry("Typing"));

		Assert.HasCount(2, history.UndoSteps.Select(step => step.Description));
	}

	[TestMethod]
	public async Task Record_AfterAnUndo_DoesNotMergeIntoTheOlderEntry()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("older") { MergesWith = newer => newer.Description == "typing" });
		history.Record(new RecordingUndoEntry("newest") { MergesWith = newer => newer.Description == "typing" });

		_ = await history.UndoAsync();

		history.Record(new RecordingUndoEntry("typing"));

		Assert.HasCount(2, history.UndoSteps.Select(step => step.Description), "An undo ends the run, so nothing merges across it.");
	}

	[TestMethod]
	public async Task Record_AfterAnUndoAtAnotherPlace_DoesNotMergeIntoTheOlderEntry()
	{
		UndoTestHost host = new();

		_ = host.Write("ada", "r1/a", "older", key: "drag");
		_ = host.Write("ada", "r1/b", "newest");
		_ = await host.Level.UndoAsync();
		_ = host.Write("ada", "r1/a", "typing", key: "drag");

		Assert.AreEqual("typing | older", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	public async Task Record_AfterAnUndoAndARedoOfAnotherAuthorAtAnotherPlace_StillMerges()
	{
		UndoTestHost host = new();

		_ = host.Write("ada", "r1/a", "older", key: "drag");
		_ = host.Write("grace", "r2/a", "elsewhere");

		_ = await host.Level.ForAuthor("grace").UndoAsync();
		_ = host.Write("ada", "r1/a", "between", key: "drag");
		_ = await host.Level.ForAuthor("grace").RedoAsync();
		_ = host.Write("ada", "r1/a", "newer", key: "drag");

		Assert.HasCount(1, host.Level.ForAuthor("ada").UndoSteps);
	}

	[TestMethod]
	public void Record_AfterAChangeOfAnOpenGroup_DoesNotMergeUnderIt()
	{
		UndoTestHost host = new();
		using UndoGroup group = host.Open("batch", "grace");

		_ = host.Write("ada", "r1/a", "older", key: "drag");
		_ = host.Write("grace", "r1/a", "between", group);
		_ = host.Write("ada", "r1/a", "newer", key: "drag");

		Assert.AreEqual("newer | older", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	public async Task Record_AfterARedo_DoesNotMergeIntoTheRedoneEntry()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("entry") { MergesWith = newer => newer.Description == "typing" });

		_ = await history.UndoAsync();
		_ = await history.RedoAsync();

		history.Record(new RecordingUndoEntry("typing"));

		Assert.HasCount(2, history.UndoSteps.Select(step => step.Description));
	}

	[TestMethod]
	public void Record_AfterTheSavedPoint_DoesNotMergeIntoTheEntryThatTheFileHolds()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("typing") { MergesWith = _ => true });
		history.MarkSaved();
		history.Record(new RecordingUndoEntry("typing after the save"));

		Assert.HasCount(2, history.UndoSteps.Select(step => step.Description), "A merge into the saved entry would make the saved state unreachable.");
		Assert.IsTrue(history.IsDirty);
	}

	[TestMethod]
	public void Record_AfterABarrier_StartsANewRunOfMerges()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("typing") { MergesWith = _ => true });
		history.RecordBarrier("a permanent delete");

		history.Record(new RecordingUndoEntry("first after the barrier") { MergesWith = _ => true });
		history.Record(new RecordingUndoEntry("second"));

		Assert.HasCount(1, history.UndoSteps.Select(step => step.Description), "The merge of two entries after the barrier works as before.");
	}

	[TestMethod]
	public void Record_AfterABarrierInAnotherPlace_StartsANewRunOfMerges()
	{
		UndoTestHost host = new();

		_ = host.Write("ada", "r1/a", "1", key: "typing");
		host.Level.RecordBarrier("a permanent delete", UndoPlaces.Of("r2"));
		_ = host.Write("ada", "r1/a", "2", key: "typing");

		Assert.AreEqual("2 | 1", UndoTestHost.Show(host.Level.UndoSteps));
	}

	// ---- What other flows do while the older entry is asked.

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void ABarrierWhileTheOlderEntryIsAsked_DropsWhatItCoveredWithEitherAnswer(bool isMerged)
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		RecordingUndoEntry older = new("older")
		{
			Places = UndoPlaces.Of("r1/a"),
			MergesWith = _ =>
			{
				InAnotherFlow(() => history.RecordBarrier("a permanent delete", UndoPlaces.Of("r1/b")));
				return isMerged;
			},
		};

		RecordingUndoEntry newer = new("newer") { Places = UndoPlaces.Of("r1/b") };
		List<string> events = [];

		history.Record(older);
		history.StepChanged += (_, change) => events.Add($"{change.Kind} {change.Step.Description} {change.DropKind}".TrimEnd());
		history.Record(newer);

		Assert.AreEqual(isMerged ? string.Empty : "older", UndoTestHost.Show(history.UndoSteps));
		Assert.AreEqual(isMerged ? "Extended older | Dropped older Barrier" : "Recorded newer | Dropped newer Barrier", string.Join(" | ", events));
		Assert.AreEqual(1, newer.DisposeCount);
		Assert.IsTrue(history.IsDirty);
	}

	// The step was recorded and undone after the record, so the record says nothing about its redo.
	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task AStepThatIsUndoneWhileTheOlderEntryIsAsked_KeepsItsRedo_AndOneFromBeforeDoesNot(bool isMerged)
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		Task<UndoResult>? undo = null;
		string redoWhenAsked = "nothing asked";

		RecordingUndoEntry older = new("older")
		{
			Places = UndoPlaces.Of("r1/a"),
			MergesWith = _ =>
			{
				redoWhenAsked = UndoTestHost.Show(history.RedoSteps);

				InAnotherFlow(() =>
				{
					history.Record(new RecordingUndoEntry("beside") { Places = UndoPlaces.Of("r1/b") });
					undo = history.UndoAsync().AsTask();
				});

				return isMerged;
			},
		};

		history.Record(new RecordingUndoEntry("before") { Author = "grace", Places = UndoPlaces.Of("r2/a") });
		_ = await history.UndoAsync();

		history.Record(older);
		history.Record(new RecordingUndoEntry("newer") { Places = UndoPlaces.Of("r1/a", "r2/a") });

		Assert.IsNotNull(undo);
		Assert.AreEqual(UndoOutcome.Applied, (await undo).Outcome);
		Assert.AreEqual(string.Empty, redoWhenAsked, "The record ended the redo at its own places before anybody was asked.");
		Assert.AreEqual("beside", UndoTestHost.Show(history.RedoSteps));
		Assert.AreEqual(isMerged ? "older" : "newer | older", UndoTestHost.Show(history.UndoSteps));
	}

	[TestMethod]
	public async Task ACallWhileTheOlderEntryIsAsked_SeesTheRecordAsAChangeInProgress()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		UndoStep? holder = null;
		Task<UndoResult>? undo = null;

		RecordingUndoEntry older = new("older")
		{
			Places = UndoPlaces.Of("r1/a"),
			MergesWith = _ =>
			{
				InAnotherFlow(() =>
				{
					bool isOpen = history.TryBeginGroup("batch", UndoPlaces.Of("r1/a"), out UndoGroup? group, out holder);
					Assert.IsFalse(isOpen || group is not null);

					undo = history.UndoAsync().AsTask();
				});

				return true;
			},
		};

		history.Record(older);
		history.Record(new RecordingUndoEntry("newer") { Places = UndoPlaces.Of("r1/a") });

		Assert.AreEqual("newer", holder?.Description);
		Assert.IsTrue(holder?.IsInProgress);
		Assert.IsNotNull(undo);
		Assert.AreEqual(UndoOutcome.Refused, (await undo).Outcome);
		Assert.AreEqual("older", UndoTestHost.Show(history.UndoSteps));
	}

	[TestMethod]
	public async Task ARecordOverTheOlderEntryWhileItIsAsked_StaysOverTheMergedStep()
	{
		UndoTestHost host = new();
		bool isAsked = false;

		RecordingUndoEntry older = new("older")
		{
			Author = "ada",
			Places = UndoPlaces.Of("r1/a"),
			MergesWith = _ =>
			{
				if (!isAsked)
					InAnotherFlow(() => host.Write("grace", "r1/a", "over"));

				isAsked = true;
				return true;
			},
		};

		host.Level.Record(older);
		host.Level.Record(new RecordingUndoEntry("newer") { Author = "ada", Places = UndoPlaces.Of("r1/a") });
		host.Level.Record(new RecordingUndoEntry("newest") { Author = "ada", Places = UndoPlaces.Of("r1/a") });

		Assert.AreEqual("newest | over | older", UndoTestHost.Show(host.Level.UndoSteps));

		UndoResult result = await host.Level.UndoAsync(host.Level.UndoSteps[2]);
		Assert.AreEqual("newest", result.BlockingStep?.Description);
	}

	[TestMethod]
	public void ACaptureThatMergesIntoAStepWhichABarrierEndsMeanwhile_LeavesNoStep()
	{
		UndoTestHost host = new();
		EndingKey key = new(() => InAnotherFlow(() => host.Level.RecordBarrier("purge")));
		UndoCaptureRequest<string[]> request = host.CreateRequest("drag", "ada", "r1/a") with { MergeKey = key };

		using (UndoCaptureHandle<string[]> first = host.Level.BeginCapture(request))
		{
			host.Set("r1/a", "1");
			Assert.AreEqual(UndoCaptureOutcome.Recorded, first.Commit());
		}

		using UndoCaptureHandle<string[]> second = host.Level.BeginCapture(request);
		host.Set("r1/a", "2");

		Assert.AreEqual(UndoCaptureOutcome.NoStep, second.Commit());
		Assert.IsFalse(host.Level.CanUndo);
	}

	// The group changed the place before and after the step, so neither can be undone without the other.
	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void AGroupThatEndsAroundTheOlderEntryWhileItIsAsked_BecomesOneStepWithIt(bool isMerged)
	{
		UndoTestHost host = new();
		UndoGroup group = host.Open("batch", "linus");

		_ = host.Write("linus", "r1/a", "1", group);

		host.Level.Record(
			new RecordingUndoEntry("older")
			{
				Author = "ada",
				Places = UndoPlaces.Of("r1/a"),
				MergesWith = _ =>
				{
					InAnotherFlow(() =>
					{
						_ = host.Write("linus", "r1/a", "2", group);
						group.Dispose();
					});

					return isMerged;
				},
			}
		);

		host.Level.Record(new RecordingUndoEntry("newer") { Author = "ada", Places = UndoPlaces.Of("r1/a") });

		Assert.HasCount(1, host.Level.UndoSteps);
		Assert.AreSequenceEqual(["linus", "ada"], host.Level.UndoSteps[0].Authors);
	}

	[TestMethod]
	public async Task ASaveWhileTheOlderEntryIsAsked_HoldsBothChanges()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(
			new RecordingUndoEntry("older")
			{
				MergesWith = _ =>
				{
					InAnotherFlow(history.MarkSaved);
					return true;
				},
			}
		);

		history.Record(new RecordingUndoEntry("newer"));

		Assert.IsFalse(history.IsDirty);

		_ = await history.UndoAsync();
		Assert.IsTrue(history.IsDirty);

		_ = await history.RedoAsync();
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public void Group_IsNeverMergedIntoOrFrom()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		history.Record(new RecordingUndoEntry("before") { MergesWith = _ => true });

		using (tracker.BeginGroup("Group"))
			history.Record(new RecordingUndoEntry("child") { MergesWith = _ => true });

		history.Record(new RecordingUndoEntry("after"));

		Assert.HasCount(3, history.UndoSteps.Select(step => step.Description));
	}

	[TestMethod]
	public void RecordSpanning_OverOneHistory_IsNeverMergedIntoOrFrom()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		history.Record(new RecordingUndoEntry("before") { MergesWith = _ => true });
		tracker.RecordSpanning(new RecordingUndoEntry("spanning") { MergesWith = _ => true }, [history]);
		history.Record(new RecordingUndoEntry("after"));

		Assert.AreEqual("after | spanning | before", UndoTestHost.Show(history.UndoSteps));
	}

	[TestMethod]
	public async Task Record_AfterAnObsoleteStepLeft_DoesNotMergeUnderTheChangeThatStays()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("typing") { ChecksContent = true, MergesWith = newer => newer.Description == "more typing" });
		history.Record(new RecordingUndoEntry("obsolete") { UndoReadiness = UndoReadiness.Obsolete("The item is gone.") });
		_ = await history.UndoAsync();
		history.Record(new RecordingUndoEntry("more typing"));

		Assert.AreEqual("more typing | typing", UndoTestHost.Show(history.UndoSteps));
	}

	// An undone step holds nothing in the document, so nothing stays there that the merged entry would reach under.
	[TestMethod]
	public async Task Record_AfterAnObsoleteStepLeftTheRedoList_StillMerges()
	{
		UndoTestHost host = new();

		host.Level.Record(
			new RecordingUndoEntry("obsolete")
			{
				Author = "grace",
				Places = UndoPlaces.Of("r2/a"),
				RedoReadiness = UndoReadiness.Obsolete("The item is gone."),
			}
		);

		_ = await host.Level.UndoAsync();
		_ = host.Write("ada", "r1/a", "1", key: "drag");

		Assert.AreEqual(UndoOutcome.Refused, (await host.Level.RedoAsync()).Outcome);
		Assert.IsEmpty(host.Level.RedoSteps);

		_ = host.Write("ada", "r1/a", "2", key: "drag");

		Assert.AreEqual("1", UndoTestHost.Show(host.Level.UndoSteps), "The drag is one step.");
		_ = await host.Level.UndoAsync();
		Assert.AreEqual("- - -", host.Values);
	}

	[TestMethod]
	public async Task Record_AfterAnUndoAndARedoOfAnOlderStep_DoesNotMergeIntoItOnceTheLaterStepLeft()
	{
		UndoTestHost host = new();

		_ = host.Write("ada", "r1/a", "1", key: "drag");
		_ = host.Write("ada", "r1/b", "2");

		UndoStep drag = host.Level.UndoSteps[1];
		_ = await host.Level.UndoAsync(drag);
		_ = await host.Level.RedoAsync(drag);

		host.Level.Discard(host.Level.UndoSteps[0], "the step that was discarded");
		_ = host.Write("ada", "r1/a", "3", key: "drag");

		Assert.AreEqual("3 | 1", UndoTestHost.Show(host.Level.UndoSteps), "The redo ended what the author did in one go.");
	}

	/// <summary>The undo ends the run of merges, also when the newest step of the author at that moment leaves afterward.</summary>
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task Record_AfterAnUndoUnderALaterStep_DoesNotMergeOnceThatOneLeft(bool isRedone)
	{
		UndoTestHost host = new();

		_ = host.Write("bob", "r1/a", "1", key: "drag");
		_ = host.Write("bob", "r1/b", "undone");
		_ = host.Write("bob", "r2/a", "later");

		_ = await host.Level.UndoAsync(host.Level.UndoSteps[1]);

		if (isRedone)
			_ = await host.Level.RedoAsync();

		host.Level.Discard(host.Level.UndoSteps[0], "a discard");
		_ = host.Write("bob", "r1/a", "2", key: "drag");

		Assert.AreEqual(isRedone ? "2 | undone | 1" : "2 | 1", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	public void Record_InsideACaptureOfItsPlace_DoesNotMergeUnderTheCapture()
	{
		UndoTestHost host = new();

		_ = host.Write("ada", "r1/a", "1", key: "drag");
		using UndoCaptureHandle<string[]> capture = host.Capture("resize", "grace", "r1/a");
		_ = host.Write("ada", "r1/a", "2", key: "drag");

		Assert.AreEqual("2 | 1", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	public async Task Commit_OfTheOuterOfTwoCapturesWithOneKey_UndoesToItsOwnBegin()
	{
		UndoTestHost host = new();
		UndoCaptureRequest<string[]> request = host.CreateRequest("drag", "ada", "r1/a") with { MergeKey = "drag" };

		using UndoCaptureHandle<string[]> outer = host.Level.BeginCapture(request);
		host.Set("r1/a", "1");

		using (UndoCaptureHandle<string[]> inner = host.Level.BeginCapture(request))
		{
			host.Set("r1/a", "2");
			_ = inner.Commit();
		}

		host.Set("r1/a", "3");
		_ = outer.Commit();

		Assert.HasCount(1, host.Level.UndoSteps);

		_ = await host.Level.UndoAsync();

		Assert.AreEqual("- - -", host.Values);
	}

	[TestMethod]
	public void Record_OfAMergedEntry_MovesTheRevisionOfTheHistory()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("typing") { MergesWith = _ => true });
		history.Record(new RecordingUndoEntry("more typing"));

		Assert.IsTrue(history.IsDirty);

		history.MarkSaved();

		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public void Record_WhoseMergeThrows_RecordsTheEntryAndReportsTheFault()
	{
		List<Exception> faults = [];
		UndoHistory history = new UndoTracker(reportFault: faults.Add).CreateHistory("document");

		history.Record(new ThrowingMergeEntry());
		history.Record(new RecordingUndoEntry("next"));

		Assert.HasCount(2, history.UndoSteps.Select(step => step.Description));
		Assert.HasCount(1, faults);
		Assert.IsInstanceOfType<InvalidOperationException>(faults[0]);
	}

	private static void InAnotherFlow(Action action)
	{
		Task task;

		using (ExecutionContext.SuppressFlow())
			task = Task.Run(action);

		task.Wait();
	}

	private sealed class ThrowingMergeEntry : IUndoEntry
	{
		public string Description => "throwing";

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public bool TryMerge(IUndoEntry newer) => throw new InvalidOperationException("The merge failed.");
	}

	private sealed class NamingEntry(Func<string> describe, Func<bool> merge) : IUndoEntry
	{
		public string Description => describe();

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public bool TryMerge(IUndoEntry newer) => merge();
	}

	/// <summary>A key that equals itself, and lets something happen each time that it is compared.</summary>
	private sealed class EndingKey(Action compared)
	{
		public override bool Equals(object? obj)
		{
			compared();
			return ReferenceEquals(this, obj);
		}

		public override int GetHashCode() => 1;
	}
}
