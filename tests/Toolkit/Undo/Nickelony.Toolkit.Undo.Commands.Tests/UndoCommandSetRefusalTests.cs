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
		Assert.IsNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId), "The refused step is the newest one again.");

		_isRefusing = false;
		await RunAsync(runner, UndoCommandSet.UndoCommandId);
		await RunAsync(runner, UndoCommandSet.RedoCommandId);

		Assert.IsNotNull(runner.GetUnavailableReason(UndoCommandSet.DiscardStepCommandId), "The last undo of the step was applied.");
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
