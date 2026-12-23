namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>Covers the undo and the redo of one author, and of a step that the host hands over.</summary>
[TestClass]
public sealed class UndoAuthorHistoryTests
{
	private readonly UndoTestHost _host = new();

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	[TestMethod]
	public async Task TheListsOfAnAuthor_HoldTheStepsOfThatAuthorAlone()
	{
		UndoAuthorHistory ada = Level.ForAuthor("ada");

		Assert.IsFalse(ada.CanUndo);
		Assert.IsNull(ada.NextUndo);
		Assert.AreEqual(UndoOutcome.NothingToApply, (await ada.UndoAsync(TestContext.CancellationToken)).Outcome);

		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("ada", "r1/b", "2");
		_ = _host.Write("grace", "r2/a", "3");
		_ = _host.Write(null, "r2/a", "4");

		Assert.AreEqual("2 | 1", UndoTestHost.Show(ada.UndoSteps));
		Assert.AreEqual("4", UndoTestHost.Show(Level.ForAuthor(null).UndoSteps));
		Assert.AreEqual("4 | 3 | 2 | 1", UndoTestHost.Show(Level.UndoSteps));
		Assert.AreSame(Level.UndoSteps[2], ada.NextUndo);

		_ = await ada.UndoAsync(TestContext.CancellationToken);

		Assert.IsTrue(ada.CanRedo);
		Assert.AreEqual("2", ada.NextRedo?.Description);
		Assert.AreEqual("2", UndoTestHost.Show(ada.RedoSteps));
		Assert.IsFalse(Level.ForAuthor("grace").CanRedo);

		_ = await ada.RedoAsync(TestContext.CancellationToken);

		Assert.AreEqual("1 2 4", _host.Values);
	}

	[TestMethod]
	public void ForAuthor_ComparesTheNameAsItIsWritten()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("Ada", "r1/b", "2");

		UndoAuthorHistory ada = Level.ForAuthor("ada");

		Assert.AreEqual("1", UndoTestHost.Show(ada.UndoSteps));
		Assert.AreEqual("ada", ada.Author);
		Assert.AreSame(Level, ada.History);
	}

	[TestMethod]
	public async Task AHostThatHandsAnOlderFreeStepOver_UndoesItPastTheNewestOfTheAuthor()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("ada", "r1/b", "2");
		_ = _host.Write("grace", "r1/b", "3");

		UndoAuthorHistory ada = Level.ForAuthor("ada");
		UndoStep free = ada.UndoSteps[1];

		Assert.AreEqual(UndoOutcome.Refused, (await ada.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.IsNull(free.FindBlockingStep());
		Assert.AreSame(Level.NextUndo, ada.UndoSteps[0].FindBlockingStep());

		UndoResult undone = await Level.UndoAsync(free, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("- 3 -", _host.Values);
		Assert.AreSame(free, Level.NextRedo);

		_ = await Level.RedoAsync(free, TestContext.CancellationToken);

		Assert.AreEqual("1 3 -", _host.Values);
	}

	// Only the step of grace ties the two steps of ada together, so a look at the steps of ada alone misses the order.
	[TestMethod]
	public async Task TheListOfAnAuthor_KeepsTheOrderThatTheStepsOfOthersMake()
	{
		UndoAuthorHistory ada = Level.ForAuthor("ada");
		UndoGroup batch = _host.Open("batch", "ada");

		_ = _host.Write("ada", "r1/a", "1", batch);
		_ = _host.Write("grace", "r1", "2");
		_ = _host.Write("ada", "r1/b", "3");
		_ = _host.Write("ada", "r2/a", "4", batch);
		batch.Dispose();

		Assert.AreEqual("3 | 2 | batch", UndoTestHost.Show(Level.UndoSteps));
		Assert.AreEqual("3 | batch", UndoTestHost.Show(ada.UndoSteps));
		Assert.AreSame(ada.UndoSteps[0], ada.NextUndo);

		Assert.AreEqual(UndoOutcome.Applied, (await ada.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("2 2 4", _host.Values);

		UndoResult refused = await ada.UndoAsync(TestContext.CancellationToken);
		Assert.AreEqual("2", refused.BlockingStep?.Description);
	}

	// Both groups changed something under the last step, so neither of them can be undone before it.
	[TestMethod]
	public void TwoStepsThatOneStepLiesOver_FollowIt_TheNewestFirst()
	{
		UndoGroup floors = _host.Open("floors", "ada");
		UndoGroup walls = _host.Open("walls", "grace");

		_ = _host.Write("ada", "r1/a", "1", floors);
		_ = _host.Write("grace", "r1/b", "2", walls);
		_ = _host.Write("linus", "r1", "3");
		_ = _host.Write("ada", "r2/a", "4", floors);
		_ = _host.Write("grace", "r3", "5", walls);

		floors.Dispose();
		walls.Dispose();

		Assert.AreEqual("3 | walls | floors", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public async Task TheStepOfARefusal_IsTheOneThatIsCut_UnderALaterStepOfAnotherAuthor()
	{
		(UndoHistory text, UndoStep refused) = await RefuseAsync();

		UndoResult here = await Level.UndoHereOnlyAsync(refused, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, here.Outcome, here.Message);
		Assert.AreSame(refused, here.Step);
		Assert.AreEqual("- - 2", _host.Values);
		Assert.AreEqual("typing | rename", UndoTestHost.Show(text.UndoSteps));

		UndoResult again = await Level.UndoHereOnlyAsync(refused, TestContext.CancellationToken);
		Assert.AreEqual(UndoOutcome.NothingToApply, again.Outcome);
	}

	[TestMethod]
	public async Task TheStepOfARefusal_IsTheOneThatIsDiscarded_UnderALaterStepOfAnotherAuthor()
	{
		(UndoHistory text, UndoStep refused) = await RefuseAsync();

		Level.Discard(refused, "a discarded rename");

		Assert.AreEqual("1 - 2", _host.Values, "The document keeps what the step changed.");
		Assert.AreEqual("2", UndoTestHost.Show(Level.UndoSteps));
		Assert.AreEqual("typing", UndoTestHost.Show(text.UndoSteps));

		_ = await Level.UndoAsync(TestContext.CancellationToken);
		Assert.AreEqual("a discarded rename", Level.BarrierDescription);
	}

	/// <summary>
	/// Makes a rename by ada over two histories, which later typing of grace in the other one keeps from being undone.
	/// </summary>
	private async Task<(UndoHistory Text, UndoStep Refused)> RefuseAsync()
	{
		UndoHistory text = _host.Tracker.CreateHistory("text");

		using (_host.Tracker.BeginGroup("rename", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1");
			text.Record(new RecordingUndoEntry("text"));
		}

		_ = _host.Write("grace", "r2/a", "2");
		text.Record(new RecordingUndoEntry("typing") { Author = "grace" });

		UndoResult refused = await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		Assert.AreSame(text.NextUndo, refused.BlockingStep);
		Assert.IsNotNull(refused.Step);

		return (text, refused.Step);
	}

	[TestMethod]
	public async Task Discard_OfAStepThatIsNotOnTheUndoList_DoesNothing()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("ada", "r1/b", "2");

		UndoStep undone = Level.UndoSteps[0];
		_ = await Level.UndoAsync(TestContext.CancellationToken);

		using UndoGroup open = _host.Open("batch", "grace");
		_ = _host.Write("grace", "r1/a", "3", open);

		UndoStep? inProgress = Level.UndoSteps[0].FindBlockingStep();

		Assert.IsNotNull(inProgress);
		Assert.IsTrue(inProgress.IsInProgress);

		Level.Discard(undone, "a discard");
		Level.Discard(inProgress, "a discard");

		Assert.AreEqual("1", UndoTestHost.Show(Level.UndoSteps));
		Assert.AreEqual("2", UndoTestHost.Show(Level.RedoSteps));

		UndoHistory other = _host.Tracker.CreateHistory("other");

		_ = Assert.ThrowsExactly<ArgumentException>(() => other.Discard(undone, "a discard"));
		_ = Assert.ThrowsExactly<ArgumentException>(() => Level.Discard(undone, " "));
		_ = await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await other.UndoHereOnlyAsync(undone, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task AStepThatIsNotOnTheList_IsAnsweredAndNotRun()
	{
		_ = _host.Write("ada", "r1/a", "1");
		UndoStep step = Level.UndoSteps[0];

		UndoResult redo = await Level.RedoAsync(step, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.NothingToApply, redo.Outcome);
		Assert.AreEqual("'1' is not on the redo list.", redo.Message);

		Level.Clear();
		UndoResult gone = await Level.UndoAsync(step, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.NothingToApply, gone.Outcome);
		Assert.AreEqual("'1' is not on the undo list.", gone.Message);
		Assert.IsNull(step.FindBlockingStep());

		_host.Tree.Record(new RecordingUndoEntry("move"));

		_ = await Assert.ThrowsAsync<ArgumentException>(async () => await Level.UndoAsync(_host.Tree.UndoSteps[0], TestContext.CancellationToken));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await Level.UndoAsync(step: null!, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task AStepThatChangedInTheQueue_IsChosenAnewWhenItsTurnComes()
	{
		GatedUndoEntry gated = new("gated") { Author = "ada", Places = UndoPlaces.Of("r1/a") };

		Level.Record(gated);
		ValueTask<UndoResult> running = Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);
		await gated.UndoStarted;

		_ = _host.InOwnFlow(() => _host.Write("ada", "r1/b", "2"));
		ValueTask<UndoResult> waiting = _host.InOwnFlow(() => Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken));

		gated.ReleaseUndo();

		Assert.AreEqual("gated", (await running).Description);
		Assert.AreEqual("2", (await waiting).Description, "The record that waited landed before the next undo chose its step.");
	}

	[TestMethod]
	public async Task AnUndoForAll_WhereARunHoldsTheHistory_WaitsForItAndNeverRunsBesideIt()
	{
		GatedUndoEntry gated = new("gated") { Author = "ada", Places = UndoPlaces.Of("r1/a") };

		_ = _host.Write("grace", "r2/a", "1");
		Level.Record(gated);

		ValueTask<UndoResult> running = Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);
		await gated.UndoStarted;

		ValueTask<UndoResult> waiting = _host.InOwnFlow(() => Level.ForAuthor("grace").UndoAsync(TestContext.CancellationToken));

		Assert.IsFalse(waiting.IsCompleted);
		Assert.AreEqual("- - 1", _host.Values);

		gated.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await running).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await waiting).Outcome);
		Assert.AreEqual("- - -", _host.Values);
	}
}
