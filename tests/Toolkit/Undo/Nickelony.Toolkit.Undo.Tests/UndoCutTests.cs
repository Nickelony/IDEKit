namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers the rest of a step whose part of one history was undone alone. It is a step like any other, whatever happened
/// while the part ran.
/// </summary>
[TestClass]
public sealed class UndoCutTests
{
	private readonly UndoTestHost _host = new();

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	private UndoHistory Tree => _host.Tree;

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task TheRest_JoinsAGroupThatClosedMeanwhileOverItAndUnderIt(bool isApplied)
	{
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

		UndoGroup move = _host.Open("move", "ada");
		UndoGroup batch = _host.Open("batch", "grace");

		void EndBatch()
		{
			batch.Dispose();

			if (!isApplied)
				source.Cancel();
		}

		_ = _host.Write("ada", "r2/a", "1", move, onCheck: EndBatch);

		_ = _host.Write("ada", "r1/a", "2", move, Tree);
		_ = _host.Write("grace", "r1/b", "3", batch, Tree);
		_ = _host.Write("ada", "r1/b", "4", move, Tree);
		_ = _host.Write("grace", "r1/a", "5", batch, Tree);
		move.Dispose();

		UndoResult here = await Level.UndoHereOnlyAsync(Level.UndoSteps[0], source.Token);

		Assert.AreEqual(isApplied ? UndoOutcome.Applied : UndoOutcome.Canceled, here.Outcome);
		Assert.AreEqual("move, batch", UndoTestHost.Show(Tree.UndoSteps));

		Assert.AreEqual(UndoOutcome.Applied, (await Tree.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("- - -", _host.Values);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task TheRest_KeepsTheLimitsOfItsHistory(bool isApplied)
	{
		UndoHistory limited = _host.Tracker.CreateHistory("limited", new UndoHistoryOptions { MaxDepth = 2 });
		UndoGroup move = _host.Open("move", "ada");

		_ = _host.Write(
			"ada",
			"r2/a",
			"1",
			move,

			onCheck: () =>
				_host.InOwnFlow(() =>
				{
					for (int number = 1; number <= 4; number++)
						_ = _host.Write("grace", "r1/a", $"typed {number}", history: limited);

					return true;
				}),

			onUndo: () =>
			{
				if (isApplied)
					return;

				// The step cannot be whole again once another flow took a part of it back.
				Assert.IsTrue(_host.InOwnFlow(() => Tree.UndoAsync(TestContext.CancellationToken)).IsCompletedSuccessfully);
				throw new UndoRefusedException(UndoReadiness.Blocked("The view is busy."));
			}
		);

		_ = _host.Write("ada", "r1/b", "2", move, limited);
		Tree.Record(new RecordingUndoEntry("node") { Author = "ada" }, move);
		move.Dispose();

		UndoResult here = await Level.UndoHereOnlyAsync(Level.UndoSteps[0], TestContext.CancellationToken);

		Assert.AreEqual(isApplied ? UndoOutcome.Applied : UndoOutcome.Refused, here.Outcome);
		Assert.AreEqual("typed 4 | typed 3 | move", UndoTestHost.Show(limited.UndoSteps));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task TheRest_LeavesWhenNoHistoryShowsIt_UnlessTheStepStaysWhole(bool isApplied)
	{
		UndoHistory off = _host.Tracker.CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });
		RecordingUndoEntry hidden = new("hidden");

		using (_host.Tracker.BeginGroup("move"))
		{
			off.Record(hidden);
			Level.Record(new RecordingUndoEntry("shown") { UndoFailure = isApplied ? null : new UndoRefusedException(UndoReadiness.Blocked("The view is busy.")) });
		}

		UndoResult here = await Level.UndoHereOnlyAsync(Level.UndoSteps[0], TestContext.CancellationToken);
		off.MaxDepth = 5;

		Assert.AreEqual(isApplied ? UndoOutcome.Applied : UndoOutcome.Refused, here.Outcome);
		Assert.AreEqual(isApplied ? 1 : 0, hidden.DisposeCount);
		Assert.AreEqual(isApplied ? string.Empty : "move", UndoTestHost.Show(off.UndoSteps));
		Assert.AreEqual(isApplied ? string.Empty : "move", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public async Task TheRest_JoinsNothingWhileAnotherUndoUsesIt()
	{
		UndoGroup move = _host.Open("move", "ada");
		UndoGroup batch = _host.Open("batch", "grace");

		GatedUndoEntry slow = new("slow") { Places = UndoPlaces.Of("r2") };
		Task<UndoResult>? here = null;
		string? meanwhile = null;

		UndoStep? ended = null;
		Tree.StepChanged += (_, args) => ended ??= args.Kind == UndoStepChangeKind.Recorded && args.Step.Description == "batch" ? args.Step : null;

		void EndBatchAndThePart()
		{
			_ = _host.InOwnFlow(() => _host.Write("grace", "r1/a", "4", batch, Tree));
			batch.Dispose();

			slow.ReleaseUndo();
			Assert.IsTrue(here?.Wait(TimeSpan.FromSeconds(10), TestContext.CancellationToken));

			meanwhile = UndoTestHost.Show(Tree.UndoSteps);
			Assert.AreEqual("move", ended?.FindBlockingStep()?.Description, "The two lie over each other, and no step is in its own way.");
		}

		Level.Record(slow, move);
		_ = _host.Write("ada", "r1/a", "1", move, Tree, onCheck: EndBatchAndThePart);
		_ = _host.Write("grace", "r1/b", "2", batch, Tree);
		_ = _host.Write("ada", "r1/b", "3", move, Tree);
		move.Dispose();

		here = _host.InOwnFlow(() => Level.UndoHereOnlyAsync(Level.UndoSteps[0], TestContext.CancellationToken).AsTask());
		await slow.UndoStarted;

		using (batch.Enter())
			Assert.AreEqual(UndoOutcome.Refused, (await Tree.UndoAsync(TestContext.CancellationToken)).Outcome);

		Assert.AreEqual(string.Empty, meanwhile, "None of the two can be undone without the other, and one of them was in use.");
		Assert.AreEqual("move, batch", UndoTestHost.Show(Tree.UndoSteps));
	}

	// A part that changed nothing is one step with the rest again, but not while the entries of the rest are in use.
	[TestMethod]
	public async Task TheRest_StaysAStepOfItsOwn_WhenAnotherUndoUsesItAtTheRefusalOfThePart()
	{
		GatedUndoCheck check = new();
		Task<UndoResult>? rest = null;

		using (_host.Tracker.BeginGroup("move", "ada"))
		{
			Level.Record(
				new RecordingUndoEntry("part")
				{
					OnUndo = () => rest = _host.InOwnFlow(() => Tree.UndoAsync(TestContext.CancellationToken).AsTask()),
					UndoFailure = new UndoRefusedException(UndoReadiness.Blocked("The view is busy.")),
				}
			);

			Tree.Record(new RecordingUndoEntry("rest") { UndoCheck = check.CheckAsync });
		}

		UndoResult here = await Level.UndoHereOnlyAsync(Level.UndoSteps[0], TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, here.Outcome);
		Assert.IsTrue(check.Started.IsCompleted);
		Assert.IsNotNull(rest);

		check.Release();

		Assert.AreEqual(UndoOutcome.Applied, (await rest).Outcome);
		Assert.AreEqual("move", UndoTestHost.Show(Level.UndoSteps));
		Assert.AreEqual("move", UndoTestHost.Show(Tree.RedoSteps));
		Assert.IsEmpty(Tree.UndoSteps);
	}

	// The other history asked for nothing, so it keeps the undo of its own part.
	[TestMethod]
	[DataRow("part", "", "move")]
	[DataRow("rest", "move", "")]
	public async Task APartThatItsHistoryForgetsMeanwhile_LeavesTheOtherOneAlone_WhenTheEntryRefuses(string cleared, string inLevel, string inTree)
	{
		using (_host.Tracker.BeginGroup("move", "ada"))
		{
			Level.Record(
				new RecordingUndoEntry("part")
				{
					OnUndo = (cleared == "part" ? Level : Tree).ClearOwnEntries,
					UndoFailure = new UndoRefusedException(UndoReadiness.Blocked("The view is busy.")),
				}
			);

			Tree.Record(new RecordingUndoEntry("rest"));
		}

		UndoResult here = await Level.UndoHereOnlyAsync(Level.UndoSteps[0], TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, here.Outcome);
		Assert.AreEqual(inLevel, UndoTestHost.Show(Level.UndoSteps));
		Assert.AreEqual(inTree, UndoTestHost.Show(Tree.UndoSteps));
	}

	[TestMethod]
	public async Task APartThatABarrierEndsInItsTurn_TakesTheStepsUnderItAlong_WhenItsEntryCannotRunAgain()
	{
		_ = _host.Write("ada", "r1/a", "under");

		using (_host.Tracker.BeginGroup("move", "grace"))
		{
			Level.Record(
				new RecordingUndoEntry("part")
				{
					Author = "grace",
					Places = UndoPlaces.Of("r1"),

					OnUndo = () =>
					{
						_host.InOwnFlow(() =>
						{
							Level.RecordBarrier("purge", UndoPlaces.Of("r1/b"));
							return true;
						});

						throw new UndoRefusedException(UndoReadiness.Obsolete("The room is gone."));
					},
				}
			);

			_ = _host.Write("grace", "r2/a", "rest", history: Tree);
		}

		UndoResult here = await Level.UndoHereOnlyAsync(Level.UndoSteps[0], TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, here.Outcome);
		Assert.IsFalse(Level.CanUndo, "The change of the part stays over \"under\" for good.");
	}
}
