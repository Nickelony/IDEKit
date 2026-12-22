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

		history.Record(new RecordingUndoEntry("typing") { MergesWith = newer => newer.Description == "more typing" });
		history.Record(new RecordingUndoEntry("obsolete") { UndoReadiness = UndoReadiness.Obsolete("The item is gone.") });
		_ = await history.UndoAsync();
		history.Record(new RecordingUndoEntry("more typing"));

		Assert.AreEqual("more typing | typing", UndoTestHost.Show(history.UndoSteps));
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

	private sealed class ThrowingMergeEntry : IUndoEntry
	{
		public string Description => "throwing";

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public bool TryMerge(IUndoEntry newer) => throw new InvalidOperationException("The merge failed.");
	}
}
