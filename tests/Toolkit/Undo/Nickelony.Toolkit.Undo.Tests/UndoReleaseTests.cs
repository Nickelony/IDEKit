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

		for (int attempt = 0; attempt < 20 && entry.IsAlive; attempt++)
		{
			await Task.Delay(10, TestContext.CancellationToken);

			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		Assert.IsFalse(entry.IsAlive);

		GC.KeepAlive(held);
		end.SetResult();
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
			entry.OnUndo = () => held.Add(Task.Run(() => end, cancellationToken));

		using (tracker.BeginGroup("batch"))
		{
			history.Record(entry);

			if (holder == "group flow")
				held.Add(Task.Run(() => end, cancellationToken));
		}

		if (holder is "result" or "run flow")
			held.Add(await history.UndoAsync(cancellationToken));

		history.Clear();
		return (reference, [.. held]);
	}
}
