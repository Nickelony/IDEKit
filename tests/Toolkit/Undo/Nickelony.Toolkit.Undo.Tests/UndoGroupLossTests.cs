namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers a group that loses a part of what it did while it is open. A step leaves as a whole, so the rest leaves when the
/// group commits, unless the group said itself that the part has no undo.
/// </summary>
[TestClass]
public sealed class UndoGroupLossTests
{
	private static readonly Dictionary<string, (Action<UndoTestHost> Make, UndoDropKind Kind, string? Barrier)> s_losses = new()
	{
		["limit"] = (host => Enumerable.Range(1, 3).ToList().ForEach(value => host.Write("grace", "r2/a", $"{value}")), UndoDropKind.LimitReached, null),
		["barrier"] = (host => host.Level.RecordBarrier("a purge", UndoPlaces.Of("r1/a")), UndoDropKind.Barrier, "a purge"),
		["discard"] = (host => host.Level.Discard(host.Level.UndoSteps[0], "a reload"), UndoDropKind.Discarded, "a reload"),
		["capture that failed"] = (FailACapture, UndoDropKind.Barrier, "\"drag\", which could not be recorded"),
	};

	private readonly UndoTestHost _host = new(new UndoHistoryOptions { MaxDepth = 3 });
	private readonly List<string> _events = [];

	public UndoGroupLossTests()
	{
		Level.StepChanged += (_, args) => _events.Add($"{args.Kind} {args.Step.Description} {args.DropKind}".TrimEnd());
	}

	public required TestContext TestContext { get; init; }

	private UndoHistory Level => _host.Level;

	public static IEnumerable<object[]> Losses => s_losses.Keys.SelectMany(name => new object[][] { [name, false], [name, true] });

	// The later change of grace lies over one of the two objects, so its loss reaches the group.
	[TestMethod]
	[DynamicData(nameof(Losses))]
	public void AGroupThatLosesAPart_LeavesAsAWhole_WheneverItCommits(string loss, bool commitsEarly)
	{
		(Action<UndoTestHost> make, UndoDropKind kind, string? barrier) = s_losses[loss];
		UndoGroup group = _host.Open("Build", "ada");

		_ = _host.Write("ada", "r1/a", "door", group);
		_ = _host.Write("ada", "r1/b", "switch", group);

		if (commitsEarly)
			group.Dispose();

		_ = _host.Write("grace", "r1/a", "edited");
		make(_host);
		group.Dispose();

		Assert.IsEmpty(Level.ForAuthor("ada").UndoSteps, "An undo of the rest would be half of the action and say that it was all.");
		Assert.AreEqual(barrier, Level.UndoSteps.Count == 0 ? Level.BarrierDescription : null);
		Assert.Contains("Recorded Build", _events);
		Assert.Contains($"Dropped Build {kind}", _events);
	}

	// Whoever made the change hears of it as of the change of any other step.
	[TestMethod]
	[DataRow("limit")]
	[DataRow("barrier")]
	[DataRow("discard")]
	[DataRow("capture that failed")]
	public void AGroupThatLosesEverything_IsRecordedAndDropped_WhenItCommits(string loss)
	{
		(Action<UndoTestHost> make, UndoDropKind kind, _) = s_losses[loss];
		UndoStep? told = null;

		UndoGroup group = _host.Open("Build", "ada");
		_ = _host.Write("ada", "r1/a", "door", group);
		_ = _host.Write("grace", "r1/a", "edited");
		make(_host);

		_events.Clear();
		Level.StepChanged += (_, args) => told = args.Step;
		group.Dispose();

		Assert.AreSequenceEqual(["Recorded Build", $"Dropped Build {kind}"], _events);
		Assert.AreEqual("r1/a", told?.Places.ToString());
		Assert.AreSequenceEqual<string?>(["ada"], [.. told!.Authors]);
		Assert.IsFalse(told.IsInProgress);
	}

	// The change came between the check and the turn of the entry that writes over it.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AGroupWhoseOnlyChangeARunWroteOver_IsRecordedAndDropped(bool isRedo)
	{
		UndoGroup? group = null;

		using (_host.Tracker.BeginGroup("step", "grace"))
		{
			_ = _host.Write("grace", isRedo ? "r2/a" : "r1/a", "1", onRedo: Type);
			_ = _host.Write("grace", isRedo ? "r1/a" : "r2/a", "2", onUndo: Type);
		}

		if (isRedo)
			_ = await Level.UndoAsync(TestContext.CancellationToken);

		group = _host.Open("Build", "ada");
		_ = isRedo ? await Level.RedoAsync(TestContext.CancellationToken) : await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreNotEqual("typed", _host["r1/a"]);

		_events.Clear();
		group.Dispose();
		Assert.AreSequenceEqual(["Recorded Build", "Dropped Build Barrier"], _events);

		void Type()
		{
			if (group is not null)
				_ = _host.InOwnFlow(() => _host.Write("ada", "r1/a", "typed", group));
		}
	}

	[TestMethod]
	public void AGroupThatLosesEverythingInTwoHistories_IsRecordedAndDroppedInBoth()
	{
		_host.Tree.StepChanged += (_, args) => _events.Add($"tree: {args.Kind} {args.Step.Places} {args.DropKind}".TrimEnd());

		UndoGroup group = _host.Open("Build", "ada");
		_ = _host.Write("ada", "r1/a", "1", group);
		_ = _host.Write("ada", "r2/a", "2", group, _host.Tree);
		_ = _host.Write("ada", "r1/b", "3", group, _host.Tree);

		Level.RecordBarrier("a purge");
		_host.Tree.RecordBarrier("a purge");

		_events.Clear();
		group.Dispose();

		Assert.AreEqual(
			"Recorded Build | tree: Recorded r1/b, r2/a | Dropped Build Barrier | tree: Dropped r1/b, r2/a Barrier",
			string.Join(" | ", _events)
		);
	}

	// The rest of the action is a step of the level alone, and the tree has to hear of its own part as well.
	[TestMethod]
	public void AGroupThatLosesAllItHadInOneHistory_IsRecordedAndDroppedThereToo()
	{
		_host.Tree.StepChanged += (_, args) => _events.Add($"tree: {args.Kind} {args.Step.Description} {args.Step.Places} {args.DropKind}".TrimEnd());

		UndoGroup group = _host.Open("Build", "ada");
		_ = _host.Write("ada", "r1/a", "1", group);
		_ = _host.Write("ada", "r2/a", "2", group, _host.Tree);
		_host.Tree.RecordBarrier("a purge");

		_events.Clear();
		group.Dispose();

		Assert.AreSequenceEqual(
			["Recorded Build", "Dropped Build Barrier", "tree: Recorded Build r2/a", "tree: Dropped Build r2/a Barrier"],
			_events
		);
	}

	// The group said itself that its change has no undo, or the document is another one.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void AGroupThatEndedItsOwnChanges_CommitsWithoutAWord(bool isClear)
	{
		using (_host.Tracker.BeginGroup("Build", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1");

			if (isClear)
				Level.Clear();
			else
				Level.RecordBarrier("a permanent delete");

			_events.Clear();
		}

		Assert.IsEmpty(_events);
	}

	[TestMethod]
	public void ABrokenGroup_TakesWhatLiesUnderIt_WhenItCommits()
	{
		_ = _host.Write("grace", "r1/b", "old");
		_ = _host.Write("grace", "r2/a", "beside");

		UndoGroup group = _host.Open("Build", "ada");
		_ = _host.Write("ada", "r1/a", "1", group);
		_ = _host.Write("ada", "r1/b", "2", group);

		Level.RecordBarrier("a purge", UndoPlaces.Of("r1/a"));
		Assert.AreEqual("beside | old", UndoTestHost.Show(Level.UndoSteps), "The group can still be taken back.");

		group.Dispose();
		Assert.AreEqual("beside", UndoTestHost.Show(Level.UndoSteps), "Nobody can undo a step under a change that stays.");
	}

	[TestMethod]
	public async Task ABrokenGroup_GivesARevertTheRest()
	{
		UndoGroup group = _host.Open("Build", "ada");
		_ = _host.Write("ada", "r1/a", "1", group);
		_ = _host.Write("ada", "r1/b", "2", group);

		Level.RecordBarrier("a purge", UndoPlaces.Of("r1/a"));
		_ = _host.Write("ada", "r2/a", "3", group);

		Assert.AreEqual(UndoOutcome.Incomplete, (await group.RevertAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("1 - -", _host.Values);
	}

	[TestMethod]
	public void ABrokenGroup_LosesTheSavedPoint_ThatHeldTheRest()
	{
		UndoGroup group = _host.Open("Build", "ada");
		_ = _host.Write("ada", "r1/a", "1", group);
		_ = _host.Write("ada", "r1/b", "2", group);

		Level.RecordBarrier("a purge", UndoPlaces.Of("r1/a"));
		group.Dispose();
		Assert.IsTrue(Level.IsDirty);

		Level.MarkSaved();
		Assert.IsFalse(Level.IsDirty, "The next save holds the rest for good.");
	}

	[TestMethod]
	public void ABrokenGroupInAGroupOfAnotherAuthor_LeavesTheOuterOneWhole()
	{
		using (_host.Tracker.BeginGroup("Outer", "ada"))
		{
			_ = _host.Write("ada", "r2/a", "1");

			UndoGroup inner = _host.Tracker.BeginGroup("Inner", "agent");
			_ = _host.Write("agent", "r1/a", "2");
			_ = _host.Write("agent", "r1/b", "3");

			_ = _host.InOwnFlow(() => Purge("r1/a"));
			inner.Dispose();
		}

		Assert.AreEqual("Outer", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public void ALossInANestedGroupOfTheSameAuthor_BreaksTheOuterOne()
	{
		using (_host.Tracker.BeginGroup("Outer", "ada"))
		{
			_ = _host.Write("ada", "r2/a", "1");

			using (_host.Tracker.BeginGroup("Inner", "ada"))
				_ = _host.Write("ada", "r1/a", "2");

			_ = _host.InOwnFlow(() => Purge("r1/a"));
		}

		Assert.IsEmpty(Level.UndoSteps);
	}

	// The first change of the group lies under the oldest step of grace, and its second one over the newest.
	[TestMethod]
	public void ALimit_KeepsTheOldestStep_WhoseLossWouldTakeTheNewestOneWithAGroup()
	{
		UndoGroup group = _host.Open("Build", "ada");
		_ = _host.Write("ada", "r1/a", "1", group);

		foreach ((string place, string value) in (ReadOnlySpan<(string, string)>)[("r1/a", "2"), ("r2/a", "3"), ("r2/a", "4")])
			_ = _host.Write("grace", place, value);

		UndoCaptureHandle<string[]> drag = _host.Capture("drag", "grace", "r1/b");
		_ = _host.Write("ada", "r1/b", "5", group);
		_host.Set("r1/b", "6");
		_ = drag.Commit();

		Assert.AreEqual("drag | 4 | 3 | 2", UndoTestHost.Show(Level.UndoSteps), "Without its first change, the group leaves at its commit and takes the drag along.");

		group.Dispose();
		Assert.AreEqual("4 | 3 | 2 | Build, drag", UndoTestHost.Show(Level.UndoSteps));
	}

	// ---- A barrier of the group itself.

	[TestMethod]
	public async Task ABarrierOfTheGroupItself_LeavesTheRestAsAStep_ThatNamesThePartWithoutUndo()
	{
		UndoGroup group = _host.Tracker.BeginGroup("Clean up", "ada");
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("ada", "r1/b", "2");

		_host.Set("r1/a", "deleted");
		Level.RecordBarrier("a permanent delete", UndoPlaces.Of("r1/a"));
		group.Dispose();

		UndoStep step = Level.UndoSteps.Single();

		Assert.AreEqual("r1/b", step.Places.ToString());
		Assert.AreEqual("a permanent delete", step.PartWithoutUndo);

		UndoResult undone = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Incomplete, undone.Outcome);
		Assert.AreEqual(
			"Part of \"Clean up\" could not be taken back, because nothing undoes a permanent delete. The rest was taken back.",
			undone.Message
		);

		Assert.AreSame(step, undone.Step);
		Assert.AreEqual("deleted - -", _host.Values);

		Assert.AreEqual(UndoOutcome.Applied, (await Level.RedoAsync(TestContext.CancellationToken)).Outcome, "The redo makes all of the step again.");
		Assert.AreEqual(UndoOutcome.Incomplete, (await Level.UndoAsync(TestContext.CancellationToken)).Outcome);
	}

	[TestMethod]
	public void SeveralBarriersOfTheGroup_AreNamedOnceEach()
	{
		using (_host.Tracker.BeginGroup("Clean up"))
		{
			Level.RecordBarrier("a permanent delete", UndoPlaces.Of("r1/a"));
			_host.Tree.RecordBarrier("a permanent delete");
			_host.Tree.RecordBarrier("a sent mail");
			_ = _host.Write(author: null, "r1/b", "2");
		}

		Assert.AreEqual("a permanent delete, a sent mail", Level.UndoSteps.Single().PartWithoutUndo);
	}

	[TestMethod]
	public async Task AStepWithoutABarrier_NamesNoPart()
	{
		using (_host.Tracker.BeginGroup("Work"))
			_ = _host.Write(author: null, "r1/b", "2");

		Level.RecordBarrier("a purge", UndoPlaces.Of("r2"));

		Assert.IsNull(Level.UndoSteps.Single().PartWithoutUndo);
		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(TestContext.CancellationToken)).Outcome);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task AnUndoInOneHistory_IsIncompleteOnlyWhereTheBarrierIs(bool isBarrierHere)
	{
		using (_host.Tracker.BeginGroup("Clean up"))
		{
			(isBarrierHere ? Level : _host.Tree).RecordBarrier("a permanent delete", UndoPlaces.Of("r1/a"));
			_ = _host.Write(author: null, "r1/b", "1");
			_ = _host.Write(author: null, "r2/a", "2", history: _host.Tree);
		}

		UndoStep whole = Level.UndoSteps.Single();
		UndoResult undone = await Level.UndoHereOnlyAsync(whole, TestContext.CancellationToken);

		Assert.AreEqual(isBarrierHere ? UndoOutcome.Incomplete : UndoOutcome.Applied, undone.Outcome);
		Assert.AreEqual(isBarrierHere ? "a permanent delete" : null, whole.PartWithoutUndo);
		Assert.AreEqual(isBarrierHere ? null : "a permanent delete", _host.Tree.UndoSteps.Single().PartWithoutUndo);
	}

	[TestMethod]
	public void ABarrierOfTheGroup_DoesNotKeepAStepThatSomethingElseBreaks()
	{
		UndoGroup group = _host.Tracker.BeginGroup("Clean up", "ada");
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("ada", "r1/b", "2");

		Level.RecordBarrier("a permanent delete", UndoPlaces.Of("r2/a"));
		_ = _host.InOwnFlow(() => Purge("r1/a"));
		group.Dispose();

		Assert.IsEmpty(Level.UndoSteps);
	}

	// ---- A cleared history.

	[TestMethod]
	public async Task AClear_EndsWhatTheGroupDidBeforeIt_AndKeepsWhatItDoesLater()
	{
		UndoGroup group = _host.Open("Build", "ada");
		_ = _host.Write("ada", "r1/a", "1", group);
		_ = _host.Write("ada", "r1/b", "2", group, _host.Tree);

		Level.Clear();
		_ = _host.Write("ada", "r2/a", "3", group);
		_ = _host.Write("ada", "r2/a", "4", group, _host.Tree);
		group.Dispose();

		Assert.AreEqual("r2/a", Level.UndoSteps.Single().Places.ToString());
		Assert.AreEqual("r2/a", _host.Tree.UndoSteps.Single().Places.ToString());

		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("1 2 -", _host.Values);
	}

	// The two groups lie over each other in turn, so the part that the clear broke takes the step of the other author along, and
	// that step lies over the rest of the group.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AClearOfTheOtherHistory_LeavesNothingThatWritesOverAnotherAuthor(bool closesFirst)
	{
		UndoGroup ada = _host.Open("Build", "ada");
		UndoGroup grace = _host.Open("Edit", "grace");

		_ = _host.Write("ada", "r2/a", "text", ada, _host.Tree);
		_ = _host.Write("ada", "r1/a", "1", ada);
		_ = _host.Write("grace", "r1/a", "2", grace);
		_ = _host.Write("ada", "r1/a", "3", ada);
		_host.Tree.Clear();
		_ = _host.Write("ada", "r1/b", "10", ada);
		_ = _host.Write("grace", "r1/b", "99", grace);

		(closesFirst ? ada : grace).Dispose();
		(closesFirst ? grace : ada).Dispose();

		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("99", _host["r1/b"], "Grace wrote last there.");
		Assert.IsEmpty(Level.UndoSteps);
	}

	[TestMethod]
	public void AClear_EndsTheTroubleOfTheDocumentThatIsGone()
	{
		UndoGroup group = _host.Open("Build", "ada");
		_ = _host.Write("ada", "r1/a", "1", group);
		Level.RecordBarrier("a purge", UndoPlaces.Of("r1/a"));

		Level.Clear();
		_ = _host.Write("ada", "r1/b", "2", group);
		group.Dispose();

		Assert.AreEqual("Build", UndoTestHost.Show(Level.UndoSteps), "What was lost is not in the next document.");
	}

	[TestMethod]
	public async Task ARevertAfterAClear_SaysWhereAPartStays()
	{
		UndoGroup group = _host.Open("Build", "ada");

		_ = _host.InOwnFlow(() =>
		{
			_host.Tracker.RecordSpanning(new RecordingUndoEntry("both"), [Level, _host.Tree], group);
			return true;
		});

		Level.Clear();
		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.Contains("so the document still holds its changes", result.Message!, "The other history still shows what the entry changed there.");
	}

	private static void FailACapture(UndoTestHost host)
	{
		int count = 0;
		UndoCaptureRequest<string[]> request = host.CreateRequest("drag", "grace", "r1/a");
		Func<string[]> read = request.CaptureState;

		UndoCaptureHandle<string[]> drag = host.Level.BeginCapture(request with { CaptureState = () => count++ == 0 ? read() : throw new IOException("The state is gone.") });

		host.Set("r1/a", "dragged");
		_ = Assert.ThrowsExactly<IOException>(() => drag.Commit());
	}

	private bool Purge(string place)
	{
		Level.RecordBarrier("a purge", UndoPlaces.Of(place));
		return true;
	}
}
