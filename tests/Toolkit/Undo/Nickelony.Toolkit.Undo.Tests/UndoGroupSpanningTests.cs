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
			CollectionAssert.AreEqual(new[] { "Rename symbol" }, history.UndoDescriptions.ToArray());

		UndoResult undone = await c.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		CollectionAssert.AreEqual(new[] { "check-undo change b and c", "check-undo change a", "undo change b and c", "undo change a" }, log.Where(line => !line.StartsWith("dispose", StringComparison.Ordinal)).ToArray());

		Assert.IsFalse(a.CanUndo || b.CanUndo || c.CanUndo);
		Assert.AreEqual("Rename symbol", b.NextRedoDescription);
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

		UndoResult result = await c.UndoHereOnlyAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);

		StringAssert.Contains(result.Message, "'b.lua'");
		StringAssert.Contains(result.Message, "'c.lua'");

		Assert.IsEmpty(log);

		CollectionAssert.AreEqual(new[] { "Typing", "Rename symbol" }, a.UndoDescriptions.ToArray());
		CollectionAssert.AreEqual(new[] { "Rename symbol" }, b.UndoDescriptions.ToArray());
		CollectionAssert.AreEqual(new[] { "Rename symbol" }, c.UndoDescriptions.ToArray());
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

		UndoResult result = await a.UndoHereOnlyAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
		CollectionAssert.AreEqual(new[] { "check-undo change a", "undo change a" }, log);

		Assert.IsFalse(a.CanUndo);

		CollectionAssert.AreEqual(new[] { "Typing", "Rename symbol" }, b.UndoDescriptions.ToArray());
		CollectionAssert.AreEqual(new[] { "Rename symbol" }, c.UndoDescriptions.ToArray());

		log.Clear();

		Assert.AreEqual(UndoOutcome.Refused, (await c.UndoAsync(TestContext.CancellationToken)).Outcome, "The typing in b still covers the step that b and c share.");
		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await c.UndoAsync(TestContext.CancellationToken)).Outcome);

		CollectionAssert.AreEqual(new[] { "check-undo Typing", "undo Typing", "check-undo change b and c", "undo change b and c" }, log.Where(line => !line.StartsWith("dispose", StringComparison.Ordinal)).ToArray());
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
		CollectionAssert.AreEqual(new[] { "Rename symbol" }, a.UndoDescriptions.ToArray());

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
}
