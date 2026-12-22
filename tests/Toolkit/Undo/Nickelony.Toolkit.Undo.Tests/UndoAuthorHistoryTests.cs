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
	public void ForAuthor_AnswersOneObjectForEachName()
	{
		Assert.AreSame(Level.ForAuthor("ada"), Level.ForAuthor("ada"));
		Assert.AreNotSame(Level.ForAuthor("ada"), Level.ForAuthor("Ada"));
		Assert.AreSame(Level.ForAuthor(null), Level.ForAuthor(null));

		Assert.AreEqual("ada", Level.ForAuthor("ada").Author);
		Assert.AreSame(Level, Level.ForAuthor("ada").History);
	}

	[TestMethod]
	public void ChangedOfAnAuthor_IsRaisedWithTheHistory()
	{
		int changedCount = 0;
		Level.ForAuthor("ada").Changed += (sender, _) => changedCount += sender == Level.ForAuthor("ada") ? 1 : 100;

		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("grace", "r1/a", "2");

		Assert.AreEqual(2, changedCount, "A step of another author can lie in the way of the next undo.");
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
