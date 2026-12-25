namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// A deletion in an object graph cuts the links that pointed at the object, and its group undoes the removal
/// before the cuts.
/// </summary>
[TestClass]
public sealed class UndoCascadeTests
{
	[TestMethod]
	public async Task UndoAsync_OfADeletion_RestoresTheObjectBeforeItsLinksAndTheLinksAtTheirIndexes()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		Level level = new(["door", "lever"], [new("t0", "door"), new("t1", "lever"), new("t2", "door")]);

		DeleteObject(level, tracker, history, name: "door");

		Assert.AreSequenceEqual(["lever"], level.Objects);
		Assert.AreSequenceEqual(["t1"], [.. level.Triggers.Select(trigger => trigger.Name)]);
		Assert.AreSequenceEqual(["Delete door"], [.. history.UndoSteps.Select(step => step.Description)]);

		UndoResult undo = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome, undo.Message);

		Assert.AreSequenceEqual(["door", "lever"], level.Objects);
		Assert.AreSequenceEqual(["t0", "t1", "t2"], [.. level.Triggers.Select(trigger => trigger.Name)]);
	}

	[TestMethod]
	public async Task RedoAsync_OfADeletion_CutsTheLinksAgainBeforeItRemovesTheObject()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		Level level = new(["door"], [new("t0", "door"), new("t1", "door")]);

		DeleteObject(level, tracker, history, name: "door");

		_ = await history.UndoAsync();

		UndoResult redo = await history.RedoAsync();

		Assert.AreEqual(UndoOutcome.Applied, redo.Outcome, redo.Message);
		Assert.IsEmpty(level.Objects);
		Assert.IsEmpty(level.Triggers);
	}

	[TestMethod]
	public async Task UndoAsync_OfADeletionWhoseLinkOwnerIsGone_BringsTheObjectBackAndSaysThatTheLinkIsMissing()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		Level level = new(["door"], [new("t0", "door")]);

		using (tracker.BeginGroup("Delete door"))
		{
			history.Record(new RecordingUndoEntry("cut t0") { UndoReadiness = UndoReadiness.Obsolete("The owner left the graph.") });

			int index = level.Objects.IndexOf("door");
			level.Triggers.Clear();
			level.RemoveObject("door");

			history.Record(UndoEntryFactory.Create("Remove door", () => level.Objects.Insert(index, "door"), () => level.RemoveObject("door")));
		}

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual(
			"Part of \"Delete door\" could not be taken back, because nothing undoes cut t0. The rest was taken back. cut t0: The owner left the graph.",
			result.Message
		);

		Assert.AreSequenceEqual(["door"], level.Objects);
	}

	// A host that wants both or none lets the entry of the object ask for the link too.
	[TestMethod]
	public async Task UndoAsync_OfADeletionThatAsksForItsLinks_KeepsTheTwoTogether()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> objects = [];

		static UndoReadiness Ask() => UndoReadiness.Obsolete("The owner left the graph.");

		using (tracker.BeginGroup("Delete door"))
		{
			history.Record(new RecordingUndoEntry("cut t0") { UndoReadiness = Ask() });
			history.Record(UndoEntryFactory.Create("Remove door", () => objects.Add("door"), () => objects.Remove("door"), checkUndo: Ask));
		}

		Assert.AreEqual(UndoOutcome.Refused, (await history.UndoAsync()).Outcome);
		Assert.IsEmpty(objects);
		Assert.IsFalse(history.CanUndo);
	}

	private static void DeleteObject(Level level, UndoTracker tracker, UndoHistory history, string name)
	{
		using (tracker.BeginGroup($"Delete {name}"))
		{
			// The links are computed first and cut from the end, so each recorded index stays valid when the cuts run again in this order.
			(Trigger Trigger, int Index)[] links =
			[
				.. level.Triggers.Select((trigger, index) => (trigger, index)).Where(link => link.trigger.Target == name).Reverse(),
			];

			foreach ((Trigger trigger, int index) in links)
			{
				level.Triggers.RemoveAt(index);

				history.Record(
					UndoEntryFactory.Create($"Cut {trigger.Name}", () => level.AddTrigger(index, trigger), () => level.Triggers.RemoveAt(index))
				);
			}

			int objectIndex = level.Objects.IndexOf(name);
			level.RemoveObject(name);

			history.Record(UndoEntryFactory.Create($"Remove {name}", () => level.Objects.Insert(objectIndex, name), () => level.RemoveObject(name)));
		}
	}

	private sealed record Trigger(string Name, string Target);

	private sealed class Level(IEnumerable<string> objects, IEnumerable<Trigger> triggers)
	{
		public List<string> Objects { get; } = [.. objects];

		public List<Trigger> Triggers { get; } = [.. triggers];

		public void AddTrigger(int index, Trigger trigger)
		{
			if (!Objects.Contains(trigger.Target))
				throw new InvalidOperationException($"The target '{trigger.Target}' of '{trigger.Name}' is not in the level.");

			Triggers.Insert(index, trigger);
		}

		public void RemoveObject(string name)
		{
			if (Triggers.Exists(trigger => trigger.Target == name))
				throw new InvalidOperationException($"A trigger still targets '{name}'.");

			_ = Objects.Remove(name);
		}
	}
}
