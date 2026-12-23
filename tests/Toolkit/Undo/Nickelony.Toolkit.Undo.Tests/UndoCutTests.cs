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
	public async Task TheRest_KeepsTheLimitsOfItsHistory()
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
				})
		);

		_ = _host.Write("ada", "r1/b", "2", move, limited);
		move.Dispose();

		_ = await Level.UndoHereOnlyAsync(Level.UndoSteps[0], TestContext.CancellationToken);

		Assert.AreEqual("typed 4 | typed 3 | move", UndoTestHost.Show(limited.UndoSteps));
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
