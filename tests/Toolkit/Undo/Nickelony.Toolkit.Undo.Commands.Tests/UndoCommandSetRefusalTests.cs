using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.Undo.Commands.Tests;

/// <summary>Covers the two commands that take an undo past a step that it refused.</summary>
[TestClass]
public sealed class UndoCommandSetRefusalTests
{
	private readonly UndoTracker _tracker = new();
	private readonly List<string> _log = [];

	private UndoHistory _level = null!;
	private UndoHistory _script = null!;

	private bool _isRefusing;

	public required TestContext TestContext { get; set; }

	[TestInitialize]
	public void CreateHistories()
	{
		_level = _tracker.CreateHistory("level");
		_script = _tracker.CreateHistory("script");
		_tracker.ActiveHistory = _level;
	}

	private IUndoEntry Entry(string description, string? place = null, string? author = null)
	{
		return UndoEntryFactory.Create(
			description,
			() => _log.Add($"undo {description}"),
			() => _log.Add($"redo {description}"),
			place is null ? null : UndoPlaces.Of(place),
			author
		);
	}

	// Its check throws while the test says so, as a check that reads a broken file does each time.
	private IUndoEntry RefusingEntry(string description, string? author = null)
	{
		_isRefusing = true;

		return UndoEntryFactory.Create(
			description,
			() => _log.Add($"undo {description}"),
			() => { },
			UndoPlaces.Of(description),
			author,
			checkUndo: () => _isRefusing ? throw new InvalidOperationException("The file cannot be read.") : UndoReadiness.Ready
		);
	}

	private static CommandRunner CreateRunner(UndoCommandSet commands)
	{
		var runner = new CommandRunner(
			new CommandCatalog([.. commands.Commands, .. commands.RefusalCommands]),
			new CommandRunnerOptions { BeginUndoGroup = commands.BeginGroup }
		);

		commands.Attach(runner);
		return runner;
	}

	private Task<CommandRunResult> RunAsync(CommandRunner runner, string command) =>
		runner.RunAsync(new CommandRunRequest(command), TestContext.CancellationToken);

	[TestMethod]
	public async Task AStepThatIsRefusedEachTime_CanBeDiscarded_AndTheStepsInOtherPlacesStay()
	{
		using var commands = new UndoCommandSet(_tracker);
		CommandRunner runner = CreateRunner(commands);

		Assert.AreSequenceEqual(
			[UndoCommandSet.UndoHereOnlyCommandId, UndoCommandSet.DiscardStepCommandId],
			commands.RefusalCommands.Select(command => command.Id)
		);

		Assert.AreEqual("Nothing to undo.", runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId));

		_level.Record(Entry("floor", "floor"));
		_level.Record(RefusingEntry("walls"));

		Assert.AreEqual("No undo of the newest step was refused.", runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId));
		Assert.AreEqual(CommandRunOutcome.Unavailable, (await RunAsync(runner, UndoCommandSet.DiscardStepCommandId)).Outcome);

		await RunAsync(runner, UndoCommandSet.UndoCommandId);

		Assert.IsNull(runner.GetUnavailableReason(UndoCommandSet.UndoHereOnlyCommandId));
		Assert.IsNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId));
		Assert.AreEqual("Discard walls", commands.RefusalCommands[1].GetContextTitle());

		Assert.AreEqual(CommandRunOutcome.Completed, (await RunAsync(runner, UndoCommandSet.DiscardStepCommandId)).Outcome);
		Assert.IsNotNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId), "Nothing refused the step below.");

		await RunAsync(runner, UndoCommandSet.UndoCommandId);
		Assert.AreSequenceEqual(["undo floor"], _log);
		Assert.AreEqual("the discarded step 'walls'", _level.BarrierDescription);
	}

	[TestMethod]
	public async Task AStepBlockedInAnotherHistory_IsUndoneHereAlone()
	{
		using var commands = new UndoCommandSet(_tracker);
		CommandRunner runner = CreateRunner(commands);

		using (_tracker.BeginGroup("Rename"))
		{
			_level.Record(Entry("here"));
			_script.Record(Entry("there"));
		}

		_script.Record(Entry("typing"));
		await RunAsync(runner, UndoCommandSet.UndoCommandId);

		Assert.AreEqual("Undo Rename here only", commands.RefusalCommands[0].GetContextTitle());

		CommandRunResult here = await RunAsync(runner, UndoCommandSet.UndoHereOnlyCommandId);

		Assert.Contains("applied", here.Value?.GetRawText()!);
		Assert.AreSequenceEqual(["undo here"], _log);
		Assert.HasCount(2, _script.UndoSteps);
		Assert.IsNotNull(runner.GetUnavailableReason(UndoCommandSet.UndoHereOnlyCommandId));
	}

	[TestMethod]
	public async Task ASecondRefusal_IsAnAnswer_AndLeavesTheOtherWayOpen()
	{
		using var commands = new UndoCommandSet(_tracker);
		CommandRunner runner = CreateRunner(commands);

		_level.Record(RefusingEntry("walls"));
		await RunAsync(runner, UndoCommandSet.UndoCommandId);

		CommandRunResult here = await RunAsync(runner, UndoCommandSet.UndoHereOnlyCommandId);

		Assert.AreEqual(CommandRunOutcome.Completed, here.Outcome, here.Message);
		Assert.Contains("refused", here.Value?.GetRawText()!);
		Assert.IsNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId));
	}

	// The key of a text editor calls the history and runs no command.
	[TestMethod]
	public async Task ARefusalOfACallThatIsNoCommand_CountsAndReachesTheSurfaces()
	{
		using var commands = new UndoCommandSet(_tracker);
		CommandRunner runner = CreateRunner(commands);

		_level.Record(RefusingEntry("walls"));

		List<string?> told = [];

		runner.CommandStateChanged += (_, e) => told.Add(e.CommandId);
		await _level.UndoAsync(TestContext.CancellationToken);

		Assert.Contains(UndoCommandSet.UndoHereOnlyCommandId, told);
		Assert.Contains(UndoCommandSet.DiscardStepCommandId, told);
		Assert.IsNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId));
	}

	[TestMethod]
	public async Task ANewerStepOrAnAppliedUndo_EndsTheOffer()
	{
		using var commands = new UndoCommandSet(_tracker);
		CommandRunner runner = CreateRunner(commands);

		_level.Record(RefusingEntry("walls"));
		await RunAsync(runner, UndoCommandSet.UndoCommandId);

		_level.Record(Entry("floor", "floor"));
		Assert.IsNotNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId), "Nothing refused the newest step.");

		await RunAsync(runner, UndoCommandSet.UndoCommandId);
		Assert.IsNotNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId), "Nobody asked for the refused step since the newer one.");

		await RunAsync(runner, UndoCommandSet.UndoCommandId);
		Assert.IsNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId), "It is refused again.");

		_isRefusing = false;
		await RunAsync(runner, UndoCommandSet.UndoCommandId);
		await RunAsync(runner, UndoCommandSet.RedoCommandId);

		Assert.IsNotNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId), "The last undo of the step was applied.");
	}

	// The step is one thing on two histories, so what one of them hears of its last undo holds for the other.
	[TestMethod]
	public async Task AStepOfTwoHistories_IsOfferedInBothAfterARefusal_AndInNoneAfterItRanFromOneOfThem()
	{
		using var commands = new UndoCommandSet(_tracker);
		CommandRunner runner = CreateRunner(commands);

		using (_tracker.BeginGroup("Rename"))
		{
			_level.Record(RefusingEntry("here"));
			_script.Record(Entry("there"));
		}

		await RunAsync(runner, UndoCommandSet.UndoCommandId);

		AssertOffered(true, _level);
		AssertOffered(true, _script);
		Assert.IsTrue(_script.NextUndo!.WasRefused);

		_isRefusing = false;

		await _script.UndoAsync(TestContext.CancellationToken);
		await _script.RedoAsync(TestContext.CancellationToken);

		AssertOffered(false, _script);
		AssertOffered(false, _level);
		Assert.IsFalse(_level.NextUndo!.WasRefused);

		void AssertOffered(bool isOffered, UndoHistory history)
		{
			_tracker.ActiveHistory = history;
			Assert.AreEqual(isOffered, runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId) is null);
		}
	}

	[TestMethod]
	public async Task ANewerStepInAnotherHistoryOfTheStep_EndsTheOfferToo()
	{
		using (_tracker.BeginGroup("Rename"))
		{
			_level.Record(RefusingEntry("here"));
			_script.Record(Entry("there", "name"));
		}

		await _level.UndoAsync(TestContext.CancellationToken);
		Assert.IsTrue(_level.NextUndo!.WasRefused);

		_script.Record(Entry("typing", "text"));
		Assert.IsFalse(_level.NextUndo!.WasRefused);
	}

	// An agent that records all the time would otherwise leave the user a moment between two of its steps.
	[TestMethod]
	public async Task StepsOfAnotherAuthorInOtherPlaces_LeaveTheOffer()
	{
		using var commands = new UndoCommandSet(_tracker, new UndoCommandOptions { ResolveAuthor = () => "ada" });
		CommandRunner runner = CreateRunner(commands);

		_level.Record(RefusingEntry("walls", "ada"));

		for (int step = 0; step < 5; step++)
		{
			await RunAsync(runner, UndoCommandSet.UndoCommandId);
			_level.Record(Entry($"light {step}", "light", "agent"));

			Assert.IsNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId));
			Assert.IsNull(runner.GetUnavailableReason(UndoCommandSet.UndoHereOnlyCommandId));
		}

		_ = await _level.ForAuthor("agent").UndoAsync(TestContext.CancellationToken);
		_ = await _level.ForAuthor("agent").RedoAsync(TestContext.CancellationToken);

		Assert.AreEqual(CommandRunOutcome.Completed, (await RunAsync(runner, UndoCommandSet.DiscardStepCommandId)).Outcome);
		Assert.HasCount(5, _level.UndoSteps);
	}

	[TestMethod]
	[DataRow("walls", "agent", DisplayName = "over it")]
	[DataRow("light", "ada", DisplayName = "of its author")]
	public async Task ANewerStep_OverTheRefusedOneOrOfItsAuthor_EndsTheOfferForGood(string place, string author)
	{
		_level.Record(RefusingEntry("walls", "ada"));
		_ = await _level.UndoAsync(TestContext.CancellationToken);

		UndoStep walls = _level.UndoSteps.Single();
		Assert.IsTrue(walls.WasRefused);

		_level.Record(Entry("newer", place, author));
		Assert.IsFalse(walls.WasRefused);

		_ = await _level.UndoAsync(TestContext.CancellationToken);
		Assert.IsFalse(walls.WasRefused, "Nobody has asked for it since.");
	}

	// The part that was undone here leaves a step that nobody has asked for yet.
	[TestMethod]
	public async Task AnUndoHereOnly_EndsTheOfferOfTheRest()
	{
		using (_tracker.BeginGroup("Rename"))
		{
			_level.Record(Entry("here"));
			_script.Record(RefusingEntry("there"));
		}

		await _level.UndoAsync(TestContext.CancellationToken);
		Assert.IsTrue(_script.NextUndo!.WasRefused);

		UndoResult here = await _level.UndoHereOnlyAsync(_level.NextUndo!, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, here.Outcome);
		Assert.IsFalse(_script.NextUndo!.WasRefused);
	}

	[TestMethod]
	public async Task WithAnAuthor_TheOfferIsForTheStepOfThatAuthor()
	{
		string author = "ada";

		using var commands = new UndoCommandSet(_tracker, new UndoCommandOptions { ResolveAuthor = () => author });
		CommandRunner runner = CreateRunner(commands);

		_level.Record(RefusingEntry("walls", "ada"));
		_level.Record(Entry("floor", "floor", "grace"));

		await RunAsync(runner, UndoCommandSet.UndoCommandId);
		Assert.IsNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId));

		author = "grace";
		Assert.IsNotNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId));

		author = "ada";
		await RunAsync(runner, UndoCommandSet.DiscardStepCommandId);

		Assert.AreEqual("floor", _level.UndoSteps.Single().Description);
	}
}
