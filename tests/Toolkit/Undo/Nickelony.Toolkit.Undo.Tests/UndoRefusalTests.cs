namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>Covers what a refusal names: a step that can run now, however many others lie between the two.</summary>
[TestClass]
public sealed class UndoRefusalTests
{
	private readonly UndoTestHost _host = new();

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	private UndoHistory Tree => _host.Tree;

	// Each of the two groups has a change under a later step of the other history, so the two undo lists end at a step that is not free.
	[TestMethod]
	public async Task ARefusal_NamesTheStepThatNothingBlocks_AcrossTheHistories()
	{
		UndoGroup rename = _host.Open("rename", "ada");
		UndoGroup format = _host.Open("format", "grace");

		_ = _host.Write("ada", "r1/a", "1", rename, Tree);
		_ = _host.Write("grace", "r2/a", "2", format);
		_ = _host.Write("linus", "r1/a", "in the tree", history: Tree);
		_ = _host.Write("linus", "r2/a", "in the level");
		_ = _host.Write("ada", "r1/b", "3", rename);
		Tree.Record(new RecordingUndoEntry("4") { Author = "grace", Places = UndoPlaces.Of("r2/a") }, format);

		rename.Dispose();
		format.Dispose();

		int undone = 0;

		while (Level.CanUndo || Tree.CanUndo)
		{
			UndoHistory history = Level.CanUndo ? Level : Tree;
			UndoResult result = await history.UndoAsync(TestContext.CancellationToken);

			if (result.BlockingStep is { } blocking)
			{
				Assert.IsNull(blocking.FindBlockingStep());
				result = await blocking.History.UndoAsync(blocking, TestContext.CancellationToken);
			}

			Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
			undone++;
		}

		Assert.AreEqual(4, undone);
		Assert.AreEqual("- - -", _host.Values);
	}

	[TestMethod]
	public async Task ARefusal_SaysWhetherTheStepThatItNamesLiesOverTheOtherOne()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("ada", "r1", "2");

		UndoResult direct = await Level.UndoAsync(Level.UndoSteps[1], TestContext.CancellationToken);
		Assert.AreEqual("Undo '2' by 'ada' first; it came after '1'.", direct.Message);

		_ = _host.Write("ada", "r1/b", "3");

		UndoResult indirect = await Level.UndoAsync(Level.UndoSteps[2], TestContext.CancellationToken);
		Assert.AreEqual("Undo '3' by 'ada' first; it came after others that came after '1'.", indirect.Message);
	}

	[TestMethod]
	public async Task ARefusal_FollowsTheWayOverAnyNumberOfSteps()
	{
		for (int number = 1; number <= 5; number++)
			Level.Record(new RecordingUndoEntry($"{number}") { Places = UndoPlaces.Of($"p{number}", $"p{number + 1}") });

		UndoResult refused = await Level.UndoAsync(Level.UndoSteps[4], TestContext.CancellationToken);
		Assert.AreEqual("5", refused.BlockingStep?.Description);
	}

	[TestMethod]
	public async Task ARefusalOfARedo_NamesTheFirstStepOfTheWay()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("ada", "r1", "2");
		_ = _host.Write("ada", "r1/b", "3");

		for (int number = 0; number < 3; number++)
			_ = await Level.UndoAsync(TestContext.CancellationToken);

		UndoResult refused = await Level.RedoAsync(Level.RedoSteps[2], TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("1", refused.BlockingStep?.Description, "\"2\" lies under \"3\" and over \"1\".");
		Assert.Contains("Redo '1'", refused.Message!);

		Assert.AreEqual(UndoOutcome.Applied, (await Level.RedoAsync(refused.BlockingStep!, TestContext.CancellationToken)).Outcome);
	}

	[TestMethod]
	public async Task ARefusal_NamesAChangeInProgressThatTheWayEndsAt()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("ada", "r1", "2");

		using UndoGroup batch = _host.Open("batch", "grace");
		_ = _host.Write("grace", "r1/b", "3", batch);

		UndoResult refused = await Level.UndoAsync(Level.UndoSteps[1], TestContext.CancellationToken);

		Assert.AreEqual("batch", refused.BlockingStep?.Description, "\"2\" lies over \"1\" and waits for the group itself.");
		Assert.IsTrue(refused.BlockingStep?.IsInProgress);
	}

	// The step in the way holds both places in both histories, and came later than the group in only one of them.
	[TestMethod]
	public async Task ARefusedRevert_NamesTheHistoryInWhichTheStepLiesOverTheGroup()
	{
		using UndoGroup batch = _host.Open("batch", "ada");

		_ = _host.Write("ada", "r1/a", "1", batch, Tree);
		_host.Tracker.RecordSpanning(new RecordingUndoEntry("rename") { Places = UndoPlaces.Of("r1") }, [Level, Tree]);
		_ = _host.Write("ada", "r1/b", "2", batch);

		UndoResult revert = await batch.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, revert.Outcome);
		Assert.AreEqual("rename", revert.BlockingStep?.Description);
		Assert.AreSame(Tree, revert.BlockingStep?.History);
	}

	[TestMethod]
	public async Task ARefusalInsideAGroup_NamesTheHistoryInWhichTheGroupLiesOverTheStep()
	{
		using (_host.Tracker.BeginGroup("move", "ada"))
		{
			_ = _host.Write("ada", "r2/a", "1");
			_ = _host.Write("ada", "r1/a", "2", history: Tree);
		}

		using UndoGroup batch = _host.Tracker.BeginGroup("batch", "ada");
		_host.Tracker.RecordSpanning(new RecordingUndoEntry("rename") { Places = UndoPlaces.Of("r1") }, [Level, Tree]);

		UndoResult undo = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.AreEqual("batch", undo.BlockingStep?.Description);
		Assert.AreSame(Tree, undo.BlockingStep?.History);
	}

	// Such a call chose no step, although one waits.
	[TestMethod]
	public async Task ACallWithACanceledToken_NamesNoStep()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		history.Record(new RecordingUndoEntry("typing"));

		UndoResult result = await history.UndoAsync(new CancellationToken(canceled: true));

		Assert.AreEqual(UndoOutcome.Canceled, result.Outcome);
		Assert.IsNull(result.Description);
		Assert.IsNull(result.Step);
		Assert.IsTrue(history.CanUndo);
	}

	[TestMethod]
	public async Task ARefusalForAChangeInProgress_SaysWhetherTheStepWouldBeUndoneOrRedone()
	{
		_ = _host.Write(null, "r1/a", "first");
		_ = _host.Write(null, "r1/a", "second");
		_ = await Level.UndoAsync(TestContext.CancellationToken);

		using UndoCaptureHandle<string[]> capture = _host.Capture("capture", null, "r1/a");

		Assert.Contains("cannot be undone yet", (await Level.UndoAsync(TestContext.CancellationToken)).Message!);
		Assert.Contains("cannot be redone yet", (await Level.RedoAsync(TestContext.CancellationToken)).Message!);
	}

	[TestMethod]
	public async Task ARefusalOfAJoinedStep_NamesTheOtherAuthors_AndTheOneWithoutAName()
	{
		UndoGroup ofAda = _host.Open("of ada", "ada");
		UndoGroup unnamed = _host.InOwnFlow(() => _host.Tracker.BeginGroup("unnamed"));

		_ = _host.Write(null, "r1/a", "1", ofAda);
		_ = _host.Write(null, "r1/a", "2", unnamed);
		_ = _host.Write(null, "r1/a", "3", ofAda);

		ofAda.Dispose();
		unnamed.Dispose();

		string message = (await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken)).Message!;

		Assert.Contains("the author without a name", message);
		Assert.DoesNotContain("'ada'", message);
	}
}
