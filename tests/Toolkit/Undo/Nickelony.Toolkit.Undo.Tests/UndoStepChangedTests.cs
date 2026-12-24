namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>Covers what <see cref="UndoHistory.StepChanged"/> reports about the steps.</summary>
[TestClass]
public sealed class UndoStepChangedTests
{
	private readonly UndoTestHost _host = new(new UndoHistoryOptions { MaxDepth = 3 });
	private readonly List<string> _log = [];

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	[TestInitialize]
	public void Follow() => Level.StepChanged += (_, args) => _log.Add(Describe(args));

	private static string Describe(StepChangedEventArgs args) =>
		$"{args.Kind} {args.Step.Description}{(args.DropKind is { } cause ? $" ({cause})" : string.Empty)}{(args.RequestedBy is { } author ? $" for {author}" : string.Empty)}";

	private void AssertLog(params string[] expected)
	{
		Assert.AreSequenceEqual(expected, _log);
		_log.Clear();
	}

	[TestMethod]
	public async Task ARecordAnUndoAndARedo_AreReported_WithTheAuthorThatTheCallNames()
	{
		_ = _host.Write("ada", "r1/a", "1");
		AssertLog("Recorded 1");

		_ = await Level.UndoAsync(TestContext.CancellationToken);
		AssertLog("Undone 1");

		_ = await Level.ForAuthor("ada").RedoAsync(TestContext.CancellationToken);
		AssertLog("Redone 1 for ada");
	}

	[TestMethod]
	public async Task ARecordDuringTheUndoOfAnAuthor_IsNotReportedAsAskedForByThatAuthor()
	{
		GatedUndoEntry gated = new("walls") { Author = "ada", Places = UndoPlaces.Of("r1/a") };
		Level.Record(gated);
		_log.Clear();

		ValueTask<UndoResult> running = Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);
		await gated.UndoStarted;

		_ = _host.Write("grace", "r2/a", "1");
		gated.ReleaseUndo();
		_ = await running;

		AssertLog("Recorded 1", "Undone walls for ada");
	}

	[TestMethod]
	public async Task AStepThatARecordEndsDuringItsUndo_IsNotReportedAsDroppedForTheAuthorOfTheUndo()
	{
		GatedUndoEntry gated = new("walls") { Author = "ada", Places = UndoPlaces.Of("r1/a") };
		Level.Record(gated);
		_log.Clear();

		ValueTask<UndoResult> running = Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);
		await gated.UndoStarted;

		_ = _host.Write("grace", "r1/a", "1");
		gated.ReleaseUndo();
		_ = await running;

		AssertLog("Recorded 1", "Undone walls for ada", "Dropped walls (RedoEnded)");
	}

	// The barrier would end the step only once the undo is through, and the undo itself ended it by then.
	[TestMethod]
	public async Task AStepThatCannotBeDoneAgain_IsReportedAsDroppedByItsUndo_AlsoAfterABarrierMeanwhile()
	{
		_ = _host.Write("ada", "r1/a", "1", hasRedo: false, onUndo: () => _ = _host.InOwnFlow(RecordBarrier));
		_log.Clear();

		_ = await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		AssertLog("Undone 1 for ada", "Dropped 1 (RedoEnded) for ada");

		bool RecordBarrier()
		{
			Level.RecordBarrier("a purge", UndoPlaces.Of("r1"));
			return true;
		}
	}

	[TestMethod]
	public async Task ADroppedStep_IsReportedWithItsCause()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = await Level.UndoAsync(TestContext.CancellationToken);
		_log.Clear();

		_ = _host.Write("ada", "r1/a", "2");
		AssertLog("Dropped 1 (RedoEnded)", "Recorded 2");

		_ = _host.Write("ada", "r1/a", "3");
		_ = _host.Write("ada", "r1/a", "4");
		_log.Clear();
		_ = _host.Write("ada", "r1/a", "5");
		AssertLog("Recorded 5", "Dropped 2 (LimitReached)");

		Level.RecordBarrier("a purge", UndoPlaces.Of("r1/a"));
		AssertLog("Dropped 3 (Barrier)", "Dropped 4 (Barrier)", "Dropped 5 (Barrier)");

		_ = _host.Write("ada", "r1/a", "6");
		_log.Clear();
		Level.Discard(Level.UndoSteps[0], "a skipped step");
		AssertLog("Dropped 6 (Discarded)");

		_ = _host.Write("ada", "r1/a", "7");
		_log.Clear();
		Level.Clear();
		AssertLog("Dropped 7 (Cleared)");
	}

	[TestMethod]
	public async Task AFailedUndoAndAnObsoleteOne_NameTheirCause()
	{
		_ = _host.Write("ada", "r1/a", "1", fails: true);
		_log.Clear();
		_ = await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);
		AssertLog("Dropped 1 (Failed) for ada");

		Level.Record(new RecordingUndoEntry("2") { UndoReadiness = UndoReadiness.Obsolete("The item is gone.") });
		_log.Clear();
		_ = await Level.UndoAsync(TestContext.CancellationToken);
		AssertLog("Dropped 2 (Obsolete)");
	}

	[TestMethod]
	public void StepsThatJoin_AreReportedBeforeTheOneThatTookTheirPlace()
	{
		UndoGroup group = _host.Open("batch", "linus");

		_ = _host.Write("linus", "r1/a", "1", group);
		_ = _host.Write("ada", "r1/a", "2");
		_ = _host.Write("linus", "r1/a", "3", group);
		_log.Clear();

		group.Dispose();

		AssertLog("Joined 2", "Recorded batch, 2");
	}

	[TestMethod]
	public void AnEntryThatMerged_AndOneThatWasAmended_ExtendTheStepThatTookThem()
	{
		_ = _host.Write("ada", "r1/a", "1", key: "drag");
		UndoStep step = Level.UndoSteps[0];
		_log.Clear();

		_ = _host.Write("ada", "r1/b", "2", key: "drag");
		AssertLog("Extended 1");

		Assert.AreSame(step, Level.NextUndo);
		Assert.AreEqual("r1/a, r1/b", step.Places.ToString());

		RecordingUndoEntry typing = new("typing");
		Level.Record(typing);
		_log.Clear();

		Assert.IsTrue(Level.TryAmendNewest(typing, () => typing.Description = "typed on"));
		AssertLog("Extended typed on");
	}

	[TestMethod]
	public void AHandlerThatThrows_ReachesNeitherTheRecordNorTheOtherHandlers()
	{
		List<Exception> faults = [];
		UndoHistory history = new UndoTracker(reportFault: faults.Add).CreateHistory("level");
		int callCount = 0;

		history.StepChanged += (_, _) => throw new InvalidOperationException("The journal is closed.");
		history.StepChanged += (_, _) => callCount++;

		history.Record(new RecordingUndoEntry("first"));

		Assert.AreEqual(1, callCount);
		Assert.HasCount(1, faults);
	}

	// The entry that writes over it can take long, and a list of activity that follows the events shows the step meanwhile.
	[TestMethod]
	public async Task AStepThatARunWritesOver_IsReportedAsDropped_BeforeTheEntryStarts()
	{
		List<string> seen = [];
		int changes = 0;

		using (_host.Tracker.BeginGroup("two", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "first", onUndo: () => seen = [.. _log, UndoTestHost.Show(Level.UndoSteps), $"{changes} changed"]);

			_ = _host.Write("ada", "r1/b", "second", onUndo: () =>
			{
				_ = _host.InOwnFlow(() => _host.Write("grace", "r1/a", "typed"));
				_log.Clear();
				Level.Changed += (_, _) => changes++;
			});
		}

		Assert.AreEqual(UndoOutcome.Applied, (await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken)).Outcome);

		Assert.AreSequenceEqual(["Dropped typed (Barrier) for ada", "two", "1 changed"], seen);
		AssertLog("Dropped typed (Barrier) for ada", "Undone two for ada", "Dropped two (RedoEnded)");
	}

	// The part of the other history is a step of its own from the first entry on, which that history shows at once.
	[TestMethod]
	public async Task AStepThatIsCut_ChangesTheOtherHistory_BeforeTheEntryStarts()
	{
		int before = 0;
		int changes = 0;

		using (_host.Tracker.BeginGroup("two", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "here", onUndo: () => before = changes);
			_ = _host.Write("ada", "r1/b", "there", history: _host.Tree);
		}

		_host.Tree.Changed += (_, _) => changes++;

		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoHereOnlyAsync(Level.UndoSteps[0], TestContext.CancellationToken)).Outcome);
		Assert.AreEqual((1, 1), (before, changes));
	}
}
