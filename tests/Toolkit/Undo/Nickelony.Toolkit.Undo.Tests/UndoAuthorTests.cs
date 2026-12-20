namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoAuthorTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task AStepRecordedWithoutAnAuthor_HasNoAuthorOnEitherList()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		history.Record(UndoEntryFactory.Create("Mute", () => { }, () => { }));

		using (tracker.BeginGroup("Raise sectors"))
			history.Record(new RecordingUndoEntry("child"));

		Assert.IsNull(history.NextUndoAuthor);
		Assert.AreSequenceEqual([null, null], [.. history.UndoAuthors]);

		UndoResult undone = await history.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.IsNull(undone.Author);
		Assert.IsNull(history.NextRedoAuthor);
		Assert.AreSequenceEqual([null], [.. history.RedoAuthors]);
	}

	[TestMethod]
	public async Task TheAuthorOfAnEntry_FollowsItsStepToTheRedoListAndBack()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		history.Record(new RecordingUndoEntry("Mute") { Author = "user" });
		history.Record(new RecordingUndoEntry("Raise sectors") { Author = "assistant" });

		Assert.AreEqual("assistant", history.NextUndoAuthor);
		Assert.AreSequenceEqual(["assistant", "user"], [.. history.UndoAuthors]);

		UndoResult undone = await history.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("Raise sectors", undone.Description);
		Assert.AreEqual("assistant", undone.Author);
		Assert.AreEqual("user", history.NextUndoAuthor);
		Assert.AreEqual("assistant", history.NextRedoAuthor);
		Assert.AreSequenceEqual(["assistant"], [.. history.RedoAuthors]);

		UndoResult redone = await history.RedoAsync(TestContext.CancellationToken);

		Assert.AreEqual("assistant", redone.Author);
		Assert.AreEqual("assistant", history.NextUndoAuthor);
		Assert.IsNull(history.NextRedoAuthor);
		Assert.IsEmpty(history.RedoAuthors);
	}

	[TestMethod]
	public void AGroupStep_TakesTheAuthorOfTheOutermostGroupAndNotThoseOfItsChildren()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		using (UndoGroup outer = tracker.BeginGroup("Raise sectors", "assistant"))
		{
			using UndoGroup inner = tracker.BeginGroup("Move", "user");

			Assert.AreEqual("assistant", outer.Author);
			Assert.AreEqual("assistant", inner.Author, "A nested group joins the open one, so it keeps its author.");

			history.Record(new RecordingUndoEntry("first") { Author = "script" });
			history.Record(new RecordingUndoEntry("second"));
		}

		using (tracker.BeginGroup("Paint"))
			history.Record(new RecordingUndoEntry("only child") { Author = "script" });

		Assert.AreSequenceEqual(["Paint", "Raise sectors"], [.. history.UndoDescriptions]);
		Assert.AreSequenceEqual([null, "assistant"], [.. history.UndoAuthors]);
	}

	[TestMethod]
	public void BeginGroup_WithABlankAuthor_Throws()
	{
		UndoTracker tracker = new();

		_ = Assert.Throws<ArgumentException>(() => tracker.BeginGroup("Raise sectors", " "));
		_ = Assert.Throws<ArgumentNullException>(() => tracker.BeginGroup("Raise sectors", author: null!));
	}

	[TestMethod]
	public async Task CountNewestUndoStepsBy_CountsTheNewestStepsInARowAndStopsAtAStepOfAnotherAuthor()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		Assert.AreEqual(0, history.CountNewestUndoStepsBy("assistant"));

		history.Record(new RecordingUndoEntry("oldest") { Author = "assistant" });
		history.Record(new RecordingUndoEntry("by hand") { Author = "user" });

		using (tracker.BeginGroup("Raise sectors", "assistant"))
			history.Record(new RecordingUndoEntry("raise"));

		history.Record(new RecordingUndoEntry("Paint") { Author = "assistant" });

		Assert.AreEqual(2, history.CountNewestUndoStepsBy("assistant"));
		Assert.AreEqual(0, history.CountNewestUndoStepsBy("user"));

		for (int step = history.CountNewestUndoStepsBy("assistant"); step > 0; step--)
		{
			UndoResult undone = await history.UndoAsync(TestContext.CancellationToken);
			Assert.AreEqual("assistant", undone.Author);
		}

		Assert.AreEqual("by hand", history.NextUndoDescription, "The step of the other author stays.");
		Assert.AreEqual(0, history.CountNewestUndoStepsBy("assistant"));
		Assert.AreEqual(1, history.CountNewestUndoStepsBy("user"));
	}

	[TestMethod]
	public void CountNewestUndoStepsBy_StopsAtAStepWithNoAuthor()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");

		history.Record(new RecordingUndoEntry("older") { Author = "assistant" });
		history.Record(new RecordingUndoEntry("untracked"));
		history.Record(new RecordingUndoEntry("newest") { Author = "assistant" });

		Assert.AreEqual(1, history.CountNewestUndoStepsBy("assistant"));
		_ = Assert.Throws<ArgumentException>(() => history.CountNewestUndoStepsBy(""));
	}

	[TestMethod]
	public void Record_OfEntriesOfDifferentAuthors_DoesNotMergeThem()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");

		history.Record(new RecordingUndoEntry("drag") { Author = "user", MergesWith = _ => true });
		history.Record(new RecordingUndoEntry("drag") { Author = "assistant" });

		Assert.AreSequenceEqual(["assistant", "user"], [.. history.UndoAuthors]);

		history.Record(new RecordingUndoEntry("drag") { Author = "user", MergesWith = _ => true });
		history.Record(new RecordingUndoEntry("drag") { Author = "user" });

		Assert.AreSequenceEqual(["user", "assistant", "user"], [.. history.UndoAuthors], "Entries of one author merge.");
	}

	[TestMethod]
	public void ACapture_GivesItsEntryTheAuthorOfTheRequest()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		int volume = 3;

		using (
			UndoCaptureHandle<int> capture = history.BeginCapture(
				new UndoCaptureRequest<int>
				{
					Description = "Set volume",
					Author = "script",
					CaptureState = () => volume,
					ApplyState = state => volume = state,
				}
			)
		)
		{
			volume = 8;
			Assert.IsTrue(capture.Commit());
		}

		Assert.AreEqual("script", history.NextUndoAuthor);
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_KeepsTheAuthorOnEveryPartOfTheCutStep()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		using (tracker.BeginGroup("Rename symbol", "assistant"))
		{
			a.Record(new RecordingUndoEntry("change a"));
			b.Record(new RecordingUndoEntry("change b"));
		}

		b.Record(new RecordingUndoEntry("Typing") { Author = "user" });

		UndoResult undone = await a.UndoHereOnlyAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("assistant", undone.Author);
		Assert.AreEqual("assistant", a.NextRedoAuthor);
		Assert.AreSequenceEqual(["user", "assistant"], [.. b.UndoAuthors]);
	}

	[TestMethod]
	public async Task ARefusalAndTheRunCompletedEvent_CarryTheAuthorOfTheStep()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<UndoResult> completed = [];
		tracker.RunCompleted += (_, args) => completed.Add(args.Result);

		using (tracker.BeginGroup("Rename symbol", "assistant"))
			tracker.RecordSpanning(new RecordingUndoEntry("rename"), [a, b]);

		b.Record(new RecordingUndoEntry("Typing") { Author = "user" });

		UndoResult refused = await a.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("assistant", refused.Author);
		Assert.AreEqual("Typing", refused.BlockingDescription);

		Assert.HasCount(1, completed);
		Assert.AreEqual("assistant", completed[0].Author);
	}

	[TestMethod]
	public async Task UndoIfAuthorAsync_OfAStepOfAnotherAuthor_RefusesAndChangesNothing()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		List<string> log = [];

		history.Record(new RecordingUndoEntry("Paint", log) { Author = "user" });

		UndoResult result = await history.UndoIfAuthorAsync("assistant", TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.NotByAuthor, result.Outcome);
		Assert.AreEqual("Paint", result.Description);
		Assert.AreEqual("user", result.Author);
		Assert.AreEqual("'Paint' was made by 'user', not by 'assistant'.", result.Message);

		Assert.IsEmpty(log);
		Assert.AreEqual("Paint", history.NextUndoDescription);
		Assert.IsFalse(history.CanRedo);
	}

	[TestMethod]
	public async Task UndoIfAuthorAsync_OfAStepWithNoAuthor_Refuses()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		List<string> log = [];

		history.Record(new RecordingUndoEntry("Paint", log));

		UndoResult result = await history.UndoIfAuthorAsync("assistant", TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.NotByAuthor, result.Outcome);
		Assert.IsNull(result.Author);
		Assert.AreEqual("'Paint' has no author, so it was not made by 'assistant'.", result.Message);
		Assert.IsEmpty(log);
		Assert.IsTrue(history.CanUndo);
	}

	[TestMethod]
	public async Task UndoIfAuthorAsync_OfItsOwnStep_UndoesIt()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		List<string> log = [];

		history.Record(new RecordingUndoEntry("Paint", log) { Author = "assistant" });

		UndoResult result = await history.UndoIfAuthorAsync("assistant", TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
		Assert.AreEqual("assistant", result.Author);
		Assert.AreSequenceEqual(["check-undo Paint", "undo Paint"], log);
		Assert.AreEqual("assistant", history.NextRedoAuthor);
	}

	[TestMethod]
	public async Task UndoIfAuthorAsync_InALoop_UndoesTheGroupStepsOfItsAuthorAndStopsAtTheStepOfAnother()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		history.Record(new RecordingUndoEntry("by hand", log) { Author = "user" });

		using (tracker.BeginGroup("Raise sectors", "assistant"))
		{
			history.Record(new RecordingUndoEntry("raise", log));
			history.Record(new RecordingUndoEntry("texture", log) { Author = "user" });
		}

		history.Record(new RecordingUndoEntry("Light", log) { Author = "assistant" });

		List<UndoOutcome> outcomes = [];
		UndoResult result;

		do
		{
			result = await history.UndoIfAuthorAsync("assistant", TestContext.CancellationToken);
			outcomes.Add(result.Outcome);
		} while (result.Outcome == UndoOutcome.Applied);

		Assert.AreSequenceEqual([UndoOutcome.Applied, UndoOutcome.Applied, UndoOutcome.NotByAuthor], outcomes);
		Assert.AreSequenceEqual(["undo Light", "undo texture", "undo raise"], [.. log.Where(line => line.StartsWith("undo", StringComparison.Ordinal))]);
		Assert.AreEqual("by hand", history.NextUndoDescription);
	}

	[TestMethod]
	public async Task UndoIfAuthorAsync_OfASpanningGroupStepOfItsAuthor_UndoesItOnEveryHistory()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		using (tracker.BeginGroup("Rename symbol", "assistant"))
		{
			a.Record(new RecordingUndoEntry("change a"));
			b.Record(new RecordingUndoEntry("change b"));
		}

		UndoResult result = await b.UndoIfAuthorAsync("assistant", TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
		Assert.IsFalse(a.CanUndo || b.CanUndo);
	}

	[TestMethod]
	public async Task UndoIfAuthorAsync_OfAnEmptyList_HasNothingToApply_AndABlankAuthorThrows()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");

		UndoResult result = await history.UndoIfAuthorAsync("assistant", TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.NothingToApply, result.Outcome);
		_ = Assert.Throws<ArgumentException>(() => history.UndoIfAuthorAsync(" ", TestContext.CancellationToken));
		_ = Assert.Throws<ArgumentException>(() => history.RedoIfAuthorAsync("", TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task RedoIfAuthorAsync_RedoesItsOwnStepAndRefusesAStepOfAnother()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		List<string> log = [];

		history.Record(new RecordingUndoEntry("Light", log) { Author = "assistant" });
		history.Record(new RecordingUndoEntry("Paint", log) { Author = "user" });

		_ = await history.UndoAsync(TestContext.CancellationToken);
		_ = await history.UndoAsync(TestContext.CancellationToken);
		log.Clear();

		UndoResult redone = await history.RedoIfAuthorAsync("assistant", TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.AreEqual("Light", redone.Description);

		UndoResult refused = await history.RedoIfAuthorAsync("assistant", TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.NotByAuthor, refused.Outcome);
		Assert.AreEqual("user", refused.Author);
		Assert.AreSequenceEqual(["check-redo Light", "redo Light"], log);
		Assert.AreEqual("Paint", history.NextRedoDescription);
	}
}
