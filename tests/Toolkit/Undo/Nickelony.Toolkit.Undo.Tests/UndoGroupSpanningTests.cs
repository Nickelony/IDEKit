namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoGroupSpanningTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task ASpanningEntryRecordedInAnOpenGroup_JoinsTheStepOfTheGroup()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");
		UndoHistory c = tracker.CreateHistory("c.lua");

		List<string> log = [];

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a", log));
			tracker.RecordSpanning(new RecordingUndoEntry("change b and c", log), [b, c]);
		}

		foreach (UndoHistory history in new[] { a, b, c })
			Assert.AreSequenceEqual(["Rename symbol"], [.. history.UndoSteps.Select(step => step.Description)]);

		UndoResult undone = await c.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);

		Assert.AreSequenceEqual(
			["check-undo change b and c", "check-undo change a", "undo change b and c", "undo change a"],
			[.. log.Where(line => !line.StartsWith("dispose", StringComparison.Ordinal))]
		);

		Assert.IsFalse(a.CanUndo || b.CanUndo || c.CanUndo);
		Assert.AreEqual("Rename symbol", b.NextRedo?.Description);
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_OfAHistoryThatASpanningChildTiesToAnother_IsRefusedAndChangesNothing()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");
		UndoHistory c = tracker.CreateHistory("c.lua");

		List<string> log = [];

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a", log));
			tracker.RecordSpanning(new RecordingUndoEntry("change b and c", log), [b, c]);
		}

		a.Record(new RecordingUndoEntry("Typing", log));
		log.Clear();

		UndoResult result = await c.UndoHereOnlyAsync(c.UndoSteps[0], TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);

		Assert.AreEqual("'Rename symbol' is one change across several histories, so it cannot be cut.", result.Message);

		Assert.IsEmpty(log);

		Assert.AreSequenceEqual(["Typing", "Rename symbol"], [.. a.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Rename symbol"], [.. b.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Rename symbol"], [.. c.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_OfAHistoryThatNoSpanningChildTies_CutsItAndKeepsTheTiedHistoriesTogether()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");
		UndoHistory c = tracker.CreateHistory("c.lua");

		List<string> log = [];

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a", log));
			tracker.RecordSpanning(new RecordingUndoEntry("change b and c", log), [b, c]);
		}

		b.Record(new RecordingUndoEntry("Typing", log));
		log.Clear();

		UndoResult result = await a.UndoHereOnlyAsync(a.UndoSteps[0], TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
		Assert.AreSequenceEqual(["check-undo change a", "undo change a"], log);

		Assert.IsFalse(a.CanUndo);

		Assert.AreSequenceEqual(["Typing", "Rename symbol"], [.. b.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Rename symbol"], [.. c.UndoSteps.Select(step => step.Description)]);

		log.Clear();

		Assert.AreEqual(
			UndoOutcome.Refused,
			(await c.UndoAsync(TestContext.CancellationToken)).Outcome,
			"The typing in b still covers the step that b and c share."
		);

		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await c.UndoAsync(TestContext.CancellationToken)).Outcome);

		Assert.AreSequenceEqual(
			["check-undo Typing", "undo Typing", "check-undo change b and c", "undo change b and c"],
			[.. log.Where(line => !line.StartsWith("dispose", StringComparison.Ordinal))]
		);

		Assert.IsFalse(b.CanUndo || c.CanUndo);
	}

	[TestMethod]
	public void ABarrierInOneHistoryOfASpanningChild_DropsTheChildFromTheOpenGroup()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");
		UndoHistory c = tracker.CreateHistory("c.lua");

		RecordingUndoEntry spanning = new("change b and c");

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a"));
			tracker.RecordSpanning(spanning, [b, c]);

			b.RecordBarrier("a permanent delete");
		}

		Assert.AreEqual(1, spanning.DisposeCount);
		Assert.AreSequenceEqual(["Rename symbol"], [.. a.UndoSteps.Select(step => step.Description)]);

		Assert.IsFalse(b.CanUndo);
		Assert.IsFalse(c.CanUndo);
	}

	[TestMethod]
	public async Task ASpanningEntryRecordedWhileARunIsInFlight_BelongsToTheRunAndAddsNoStep()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		RecordingUndoEntry spanning = new("made by the run");
		RecordingUndoEntry entry = new("change a") { OnUndo = () => tracker.RecordSpanning(spanning, [a, b]) };

		a.Record(entry);

		Assert.AreEqual(UndoOutcome.Applied, (await a.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(1, spanning.DisposeCount);
		Assert.IsFalse(a.CanUndo || b.CanUndo);
	}

	[TestMethod]
	public async Task RecordSpanning_WithTheGroupInAFlowTheAmbientGroupDoesNotReach_JoinsTheGroup()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");
		UndoHistory c = tracker.CreateHistory("c.lua");

		using (UndoGroup group = tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a"));

			await RecordSpanningWithoutTheContextAsync(
				tracker,
				entry: new RecordingUndoEntry("alone"),
				histories: [b, c],
				group: null
			);

			await RecordSpanningWithoutTheContextAsync(
				tracker,
				entry: new RecordingUndoEntry("change b and c"),
				histories: [b, c],
				group
			);
		}

		Assert.AreSequenceEqual(["Rename symbol"], [.. a.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Rename symbol", "alone"], [.. b.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Rename symbol", "alone"], [.. c.UndoSteps.Select(step => step.Description)]);

		UndoResult undone = await a.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.IsFalse(a.CanUndo);

		Assert.AreSequenceEqual(["alone"], [.. b.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["alone"], [.. c.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public void RecordSpanning_IntoAClosedGroup_RecordsTheEntryOnItsOwn()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		UndoGroup group = tracker.BeginGroup("Step");

		a.Record(new RecordingUndoEntry("inside"));
		group.Dispose();

		tracker.RecordSpanning(new RecordingUndoEntry("late"), [a, b], group);

		Assert.AreSequenceEqual(["late", "Step"], [.. a.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["late"], [.. b.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public void RecordSpanning_WithAGroupOfAnotherTrackerOrNone_Throws()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");

		using UndoGroup foreign = new UndoTracker().BeginGroup("Step");

		Assert.ThrowsExactly<ArgumentException>(() => tracker.RecordSpanning(new RecordingUndoEntry("a"), [a], foreign));
		Assert.ThrowsExactly<ArgumentNullException>(() => tracker.RecordSpanning(new RecordingUndoEntry("a"), [a], null!));

		Assert.IsFalse(a.CanUndo);
	}

	private static Task RecordSpanningWithoutTheContextAsync(
		UndoTracker tracker,
		IUndoEntry entry,
		IReadOnlyList<UndoHistory> histories,
		UndoGroup? group
	)
	{
		Task recording;

		using (ExecutionContext.SuppressFlow())
		{
			recording = Task.Run(() =>
			{
				if (group is null)
					tracker.RecordSpanning(entry, histories);
				else
					tracker.RecordSpanning(entry, histories, group);
			});
		}

		return recording;
	}
}
