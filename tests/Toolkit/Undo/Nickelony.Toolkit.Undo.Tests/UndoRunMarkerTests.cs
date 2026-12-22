namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoRunMarkerTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task AFlowForkedInsideARun_RecordsAnEntryOnceTheRunEnded()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

		IUndoEntry? seenDuringTheRun = null;
		IUndoEntry? seenAfterTheRun = null;

		Task? background = null;

		RecordingUndoEntry entry = new("Set x");

		entry.OnUndo = () =>
		{
			seenDuringTheRun = tracker.RunningEntry;

			background = Task.Run(
				async () =>
				{
					await gate.Task;

					seenAfterTheRun = tracker.RunningEntry;
					history.Record(new RecordingUndoEntry("Background step"));
				},

				TestContext.CancellationToken
			);
		};

		history.Record(entry);

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(TestContext.CancellationToken)).Outcome);

		gate.SetResult();
		await background!;

		Assert.AreSame(entry, seenDuringTheRun);
		Assert.IsNull(seenAfterTheRun, "The run ended, so the flow that it started is no longer the run.");

		Assert.AreSequenceEqual(["Background step"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.IsFalse(history.CanRedo, "The record cleared the redo list as any record does.");
	}

	[TestMethod]
	public async Task AThreadThatRanAnEntry_RecordsAndOpensGroupsOnceTheRunEnded()
	{
		using DedicatedThreadDispatcher dispatcher = new("undo marker thread");

		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document", new UndoHistoryOptions { Dispatcher = dispatcher });

		RecordingUndoEntry entry = new("Set x") { Dispatcher = dispatcher };
		history.Record(entry);

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(TestContext.CancellationToken)).Outcome);

		IUndoEntry? seen = new RecordingUndoEntry("placeholder");

		dispatcher.Invoke(() =>
		{
			seen = tracker.RunningEntry;
			history.Record(new RecordingUndoEntry("Later step"));

			using (tracker.BeginGroup("Later group"))
				history.Record(new RecordingUndoEntry("child"));
		});

		Assert.IsNull(seen);
		Assert.AreSequenceEqual(["Later group", "Later step"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task ADispatcherThreadKeepsNoRunMarkerAfterTheCallThatSetIt()
	{
		using DedicatedThreadDispatcher dispatcher = new("undo marker thread");

		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		RecordingUndoEntry entry = new("Set x") { Dispatcher = dispatcher };
		history.Record(entry);

		_ = await history.UndoAsync(TestContext.CancellationToken);

		Assert.IsNull(dispatcher.Invoke(() => tracker.RunningEntry), "The thread of the dispatcher keeps no marker after the call that set it.");
	}

	[TestMethod]
	public async Task AFaultWhileTheWaitingRecordsApply_EndsTheRunAndLeavesTheHistoryFree()
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("document");

		GatedUndoEntry slow = new("slow");
		history.Record(slow);

		Task<UndoResult> run = history.UndoAsync(TestContext.CancellationToken).AsTask();
		await slow.UndoStarted;

		history.Record(new ThrowingBytesUndoEntry());
		history.Record(new RecordingUndoEntry("after the fault"));

		slow.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.HasCount(1, faults);

		Task<UndoResult> next = history.RedoAsync(TestContext.CancellationToken).AsTask();

		Assert.AreSame(
			next,
			await Task.WhenAny(next, Task.Delay(TimeSpan.FromSeconds(10), TestContext.CancellationToken)),
			"The lane of the history was released."
		);

		Assert.AreSequenceEqual(["after the fault"], [.. history.UndoSteps.Select(step => step.Description)]);
	}
}
