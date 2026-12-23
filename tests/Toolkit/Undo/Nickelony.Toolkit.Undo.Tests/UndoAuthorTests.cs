namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>Covers who a step belongs to, from the record to the result, the event and the parts of a cut step.</summary>
[TestClass]
public sealed class UndoAuthorTests
{
	public required TestContext TestContext { get; set; }

	private static string AuthorsOf(IEnumerable<UndoStep> steps) =>
		string.Join(", ", steps.Select(step => string.Join("+", step.Authors.Select(author => author ?? "-"))));

	[TestMethod]
	public async Task AStepRecordedWithoutAnAuthor_BelongsToTheAuthorThatHasNoName()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		history.Record(UndoEntryFactory.Create("Mute", () => { }, () => { }));

		using (tracker.BeginGroup("Raise sectors"))
			history.Record(new RecordingUndoEntry("child"));

		Assert.AreEqual("-, -", AuthorsOf(history.UndoSteps));
		Assert.HasCount(2, history.ForAuthor(null).UndoSteps);

		UndoResult undone = await history.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreSequenceEqual([null], undone.Step?.Authors ?? []);
		Assert.AreEqual("-", AuthorsOf(history.RedoSteps));
	}

	[TestMethod]
	public async Task ABlankAuthorOfAnEntry_SaysNoMoreThanNone()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");

		history.Record(new RecordingUndoEntry("Mute") { Author = " " });

		UndoResult undone = await history.ForAuthor(null).UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreSequenceEqual([null], undone.Step?.Authors ?? []);
	}

	[TestMethod]
	public async Task TheAuthorOfAnEntry_FollowsItsStepToTheRedoListAndBack()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		history.Record(new RecordingUndoEntry("Mute") { Author = "ada" });
		history.Record(new RecordingUndoEntry("Raise sectors") { Author = "linus" });

		Assert.AreEqual("linus, ada", AuthorsOf(history.UndoSteps));

		UndoStep raised = history.UndoSteps[0];
		UndoResult undone = await history.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("Raise sectors", undone.Description);
		Assert.AreSequenceEqual(["linus"], undone.Step?.Authors ?? []);
		Assert.AreEqual("ada", AuthorsOf(history.UndoSteps));
		Assert.AreEqual("linus", AuthorsOf(history.RedoSteps));
		Assert.AreSame(raised, history.NextRedo, "One object stands for the step as long as a list holds it.");

		UndoResult redone = await history.RedoAsync(TestContext.CancellationToken);

		Assert.AreSequenceEqual(["linus"], redone.Step?.Authors ?? []);
		Assert.AreSame(raised, history.NextUndo);
		Assert.IsEmpty(history.RedoSteps);
	}

	[TestMethod]
	public void AGroupStep_TakesTheAuthorOfTheGroupAndNotThoseOfItsChildren()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		using (UndoGroup outer = tracker.BeginGroup("Raise sectors", "linus"))
		{
			using UndoGroup inner = tracker.BeginGroup("Move");

			Assert.AreEqual("linus", outer.Author);
			Assert.AreEqual("linus", inner.Author, "A call that names nobody works for the author of the open group.");

			history.Record(new RecordingUndoEntry("first") { Author = "script" });
			history.Record(new RecordingUndoEntry("second"));
		}

		using (tracker.BeginGroup("Paint"))
			history.Record(new RecordingUndoEntry("only child") { Author = "script" });

		Assert.AreSequenceEqual(["Paint", "Raise sectors"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.AreEqual("-, linus", AuthorsOf(history.UndoSteps));
	}

	[TestMethod]
	public void ABlankAuthor_IsRefusedByEveryCallThatTakesOne_AndCountsAsNoneInARecord()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		UndoCaptureRequest<int> request = new()
		{
			Description = "Volume",
			Author = " ",
			CaptureState = () => 0,
			ApplyState = _ => { },
		};

		foreach (Action call in new Action[]
		{
			() => tracker.BeginGroup("Raise sectors", " "),
			() => history.TryBeginGroup("Raise sectors", UndoPlaces.Everything, out _, out _, " "),
			() => _ = history.BeginGroupAsync("Raise sectors", UndoPlaces.Everything, " "),
			() => history.TryBeginSave("Save", out _, out _, " "),
			() => history.ForAuthor(""),
			() => history.BeginCapture(request),
			() => history.TryBeginCapture(request, out _, out _),
			() => UndoEntryFactory.Create("Raise sectors", undo: () => { }, redo: () => { }, author: " "),
			() => UndoEntryFactory.Create("Raise sectors", undoAsync: _ => default, redoAsync: _ => default, author: " "),
			() => UndoEntryFactory.CreateWithoutRedo("Raise sectors", undo: () => { }, author: " "),
			() => UndoEntryFactory.CreateWithoutRedo("Raise sectors", undoAsync: _ => default, author: " "),
		})
		{
			_ = Assert.ThrowsExactly<ArgumentException>(call);
		}

		history.Record(new RecordingUndoEntry("Raise sectors") { Author = " " });

		Assert.AreEqual("-", AuthorsOf(history.UndoSteps), "A record is never refused.");
	}

	[TestMethod]
	public void Record_OfEntriesOfDifferentAuthors_DoesNotMergeThem()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");

		history.Record(new RecordingUndoEntry("drag") { Author = "ada", MergesWith = _ => true });
		history.Record(new RecordingUndoEntry("drag") { Author = "linus" });

		Assert.AreEqual("linus, ada", AuthorsOf(history.UndoSteps));

		history.Record(new RecordingUndoEntry("drag") { Author = "ada", MergesWith = _ => true });
		history.Record(new RecordingUndoEntry("drag") { Author = "ada" });

		Assert.AreEqual("ada, linus, ada", AuthorsOf(history.UndoSteps), "Entries of one author merge.");
	}

	[TestMethod]
	public void ACapture_GivesItsEntryTheAuthorAndThePlacesOfTheRequest()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		int volume = 3;

		using (
			UndoCaptureHandle<int> capture = history.BeginCapture(
				new UndoCaptureRequest<int>
				{
					Description = "Set volume",
					Author = "script",
					Places = UndoPlaces.Of("audio/volume"),
					CaptureState = () => volume,
					ApplyState = state => volume = state,
				}
			)
		)
		{
			volume = 8;
			Assert.AreEqual(UndoCaptureOutcome.Recorded, capture.Commit());
		}

		Assert.AreEqual("script", AuthorsOf(history.UndoSteps));
		Assert.AreEqual("audio/volume", history.NextUndo?.Places.ToString());
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_KeepsTheAuthorOnEveryPartOfTheCutStep()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		using (tracker.BeginGroup("Rename symbol", "linus"))
		{
			a.Record(new RecordingUndoEntry("change a"));
			b.Record(new RecordingUndoEntry("change b"));
		}

		b.Record(new RecordingUndoEntry("Typing") { Author = "ada" });

		UndoResult undone = await a.UndoHereOnlyAsync(a.UndoSteps[0], TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreSequenceEqual(["linus"], undone.Step?.Authors ?? []);
		Assert.AreEqual("linus", AuthorsOf(a.RedoSteps));
		Assert.AreEqual("ada, linus", AuthorsOf(b.UndoSteps));
	}

	[TestMethod]
	public async Task ARefusalAndTheRunCompletedEvent_CarryTheAuthorOfTheStepAndTheStepInTheWay()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("file:///scripts/b.lua");
		b.DisplayName = "b.lua";

		List<UndoResult> completed = [];
		tracker.RunCompleted += (_, args) => completed.Add(args.Result);

		using (tracker.BeginGroup("Rename symbol", "linus"))
			tracker.RecordSpanning(new RecordingUndoEntry("rename"), [a, b]);

		b.Record(new RecordingUndoEntry("Typing") { Author = "ada" });

		UndoResult refused = await a.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreSequenceEqual(["linus"], refused.Step?.Authors ?? []);

		Assert.AreSame(b.NextUndo, refused.BlockingStep);
		Assert.AreSame(b, refused.BlockingStep?.History);
		Assert.AreEqual("Undo 'Typing' by 'ada' in 'b.lua' first; it came after 'Rename symbol'.", refused.Message);

		Assert.AreSequenceEqual([refused], completed);
	}

	[TestMethod]
	public async Task ARefusal_NamesAnotherHistoryByItsDisplayName_AndNeverShowsAKey()
	{
		UndoTracker tracker = new();
		UndoHistory a = tracker.CreateHistory("file:///scripts/a.lua");
		UndoHistory b = tracker.CreateHistory("file:///scripts/b.lua");

		tracker.RecordSpanning(new RecordingUndoEntry("Rename symbol"), [a, b]);
		b.Record(new RecordingUndoEntry("Typing"));

		Assert.AreEqual(
			"Undo 'Typing' in another history first; it came after 'Rename symbol'.",
			(await a.UndoAsync(TestContext.CancellationToken)).Message
		);

		b.DisplayName = "b.lua";

		Assert.AreEqual(
			"Undo 'Typing' in 'b.lua' first; it came after 'Rename symbol'.",
			(await a.UndoAsync(TestContext.CancellationToken)).Message
		);

		Assert.AreEqual(
			"Undo 'Typing' first; it came after 'Rename symbol'.",
			(await b.UndoAsync(b.UndoSteps[1], TestContext.CancellationToken)).Message,
			"The step lies in the history that the user is in."
		);
	}
}
