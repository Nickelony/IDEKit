using System.Runtime.CompilerServices;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers that a step which left the lists keeps no entry alive, whoever still holds a part of it.
/// </summary>
[TestClass]
public sealed class UndoReleaseTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	[DataRow("journal", DisplayName = "a journal that keeps the steps of the events")]
	[DataRow("result", DisplayName = "a host that keeps the result of a run")]
	[DataRow("group flow", DisplayName = "a flow that began inside a group")]
	[DataRow("run flow", DisplayName = "a flow that began inside a run")]
	public async Task AStepThatLeft_KeepsNoEntryAlive(string holder)
	{
		TaskCompletionSource end = new(TaskCreationOptions.RunContinuationsAsynchronously);
		(WeakReference entry, object[] held) = await LeaveAsync(holder, end.Task, TestContext.CancellationToken);

		await AssertCollectedAsync(entry);

		GC.KeepAlive(held);
		end.SetResult();
	}

	[TestMethod]
	public async Task AStepThatJoinedAnotherOne_KeepsNoEntryAliveOnceThatOneLeft()
	{
		(WeakReference entry, object[] held) = JoinAndClear();

		await AssertCollectedAsync(entry);
		GC.KeepAlive(held);
	}

	[TestMethod]
	[DataRow("nothing")]
	[DataRow("a barrier of the group")]
	[DataRow("a barrier of another flow")]
	[DataRow("a clear")]
	[DataRow("a revert after a barrier")]
	public async Task AFlowThatBeganInsideAGroup_KeepsNoRemovedHistoryAlive_WhateverTheGroupLost(string loss)
	{
		(WeakReference history, object[] held) = await RemoveAsync(loss, TestContext.CancellationToken);

		await AssertCollectedAsync(history);
		GC.KeepAlive(held);
	}

	[TestMethod]
	public void AnAuthorWhoseStepsLeft_LeavesNoCounter()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxEstimatedBytes = 5 });

		for (int index = 0; index < 100; index++)
			history.Record(new RecordingUndoEntry("edit") { Author = $"task {index}", Places = UndoPlaces.Of($"p{index}"), EstimatedBytes = 1 });

		Assert.HasCount(5, history.UndoSteps);
		Assert.HasCount(5, history.List.Authors);
	}

	private async Task AssertCollectedAsync(WeakReference entry)
	{
		for (int attempt = 0; attempt < 20 && entry.IsAlive; attempt++)
		{
			await Task.Delay(10, TestContext.CancellationToken);

			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		Assert.IsFalse(entry.IsAlive);
	}

	// The group lies under the step and over it, so the two become one, which then leaves.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static (WeakReference Entry, object[] Held) JoinAndClear()
	{
		UndoTestHost host = new();
		List<object> held = [host];
		host.Level.StepChanged += (_, args) => held.Add(args);

		UndoGroup group = host.Open("batch", "linus");
		RecordingUndoEntry entry = new("typing") { Author = "ada" };

		_ = host.Write("linus", place: null, "1", group);
		host.Level.Record(entry);
		_ = host.Write("linus", place: null, "2", group);

		group.Dispose();
		host.Level.Clear();

		return (new WeakReference(entry), [.. held]);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static async Task<(WeakReference History, object[] Held)> RemoveAsync(string loss, CancellationToken cancellationToken)
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		ExecutionContext outside = ExecutionContext.Capture() ?? throw new InvalidOperationException("The flow of the test is suppressed.");
		object? flow;

		using (UndoGroup group = tracker.BeginGroup("batch"))
		{
			flow = ExecutionContext.Capture();
			history.Record(new RecordingUndoEntry("typing"));

			switch (loss)
			{
				case "a barrier of the group": history.RecordBarrier("a delete"); break;
				case "a barrier of another flow": ExecutionContext.Run(outside, _ => history.RecordBarrier("a delete"), state: null); break;
				case "a clear": history.Clear(); break;
				case "a revert after a barrier":
					ExecutionContext.Run(outside, _ => history.RecordBarrier("a delete"), state: null);
					Assert.AreEqual(UndoOutcome.Incomplete, (await group.RevertAsync(cancellationToken)).Outcome);
					break;
			}
		}

		tracker.RemoveHistory("document");
		return (new WeakReference(history), [tracker, flow!]);
	}

	// The entry lives on the stack of this method alone, so the caller holds it only through what the history gave out.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static async Task<(WeakReference Entry, object[] Held)> LeaveAsync(string holder, Task end, CancellationToken cancellationToken)
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		List<object> held = [tracker];

		RecordingUndoEntry entry = new("typing");
		WeakReference reference = new(entry);

		if (holder == "journal")
			history.StepChanged += (_, args) => held.Add(args);

		if (holder == "run flow")
			entry.OnUndo = () => held.Add(Task.Run(async () => await end, cancellationToken));

		using (tracker.BeginGroup("batch"))
		{
			history.Record(entry);

			if (holder == "group flow")
				held.Add(Task.Run(async () => await end, cancellationToken));
		}

		if (holder is "result" or "run flow")
			held.Add(await history.UndoAsync(cancellationToken));

		history.Clear();
		return (reference, [.. held]);
	}
}
