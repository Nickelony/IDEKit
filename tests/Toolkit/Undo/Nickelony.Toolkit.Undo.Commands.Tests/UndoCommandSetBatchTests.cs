using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.Undo.Commands.Tests;

/// <summary>
/// Drives batches through a runner whose undo group and batch step come from an <see cref="UndoCommandSet"/> over a real
/// tracker, so a batch is proven to be one step of the history that is kept whole or not at all.
/// </summary>
[TestClass]
public sealed class UndoCommandSetBatchTests
{
	public required TestContext TestContext { get; set; }

	public sealed record SetArguments([property: System.ComponentModel.Description("The value to set.")] int Value);

	/// <summary>A level whose one setting the commands change, each change recorded as an entry of the history.</summary>
	private sealed class Level(UndoHistory history)
	{
		public int Volume { get; private set; }

		public CommandDescriptor CreateSet(UndoPlaces? places = null) =>
			CommandDescriptor
				.Create<SetArguments, int>(
					"level.setVolume",
					CommandKind.Action,

					async (arguments, _, _) =>
					{
						await Task.Yield();

						if (arguments.Value < 0)
							throw new CommandInvalidArgumentsException("The volume cannot be negative.");

						int before = Volume;
						int after = arguments.Value;

						Volume = after;
						history.Record(UndoEntryFactory.Create("Set volume", () => Volume = before, () => Volume = after, places));

						return after;
					}
				)
				.WithTitle("Set volume");

		/// <summary>Completes when <c>level.wait</c> has started.</summary>
		public TaskCompletionSource WaitStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>Lets <c>level.wait</c> finish.</summary>
		public TaskCompletionSource WaitRelease { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>Sets the volume as an edit of the user does, in a flow that does not see the step of a batch.</summary>
		public Task EditAsUserAsync(int value)
		{
			using (ExecutionContext.SuppressFlow())
			{
				return Task.Run(() =>
				{
					int before = Volume;
					Volume = value;
					history.Record(UndoEntryFactory.Create("User edit", () => Volume = before, () => Volume = value));
				});
			}
		}

		public CommandDescriptor CreateWait() =>
			CommandDescriptor.CreateWithoutResult(
				"level.wait",
				CommandKind.Action,

				async (_, _) =>
				{
					WaitStarted.SetResult();
					await WaitRelease.Task;
				}
			);

		public CommandDescriptor CreateRead() =>
			CommandDescriptor.Create<int>("level.readVolume", CommandKind.Query, (_, _) => Task.FromResult(Volume)).WithTitle("Read volume");
	}

	private sealed class BlockedEntry : IUndoEntry
	{
		public string Description => "Set volume";

		public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => new(UndoReadiness.Blocked("The level is locked."));

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
	}

	private static CommandRunRequest Set(int value) => CommandRunRequest.Create("level.setVolume", new SetArguments(value));

	private static (CommandRunner Runner, UndoHistory History, Level Level, UndoCommandSet Set) Create(string? author = null)
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		var level = new Level(history);
		var undoCommands = new UndoCommandSet(tracker, new UndoCommandOptions { ResolveAuthor = author is null ? null : () => author });

		tracker.ActiveHistory = history;

		var runner = new CommandRunner(
			new CommandCatalog([level.CreateSet(), level.CreateRead(), level.CreateWait(), .. undoCommands.Commands]),
			new CommandRunnerOptions { BeginUndoGroup = undoCommands.BeginGroup, BeginBatchUndo = undoCommands.BeginBatch }
		);

		undoCommands.Attach(runner);

		return (runner, history, level, undoCommands);
	}

	[TestMethod]
	public async Task ABatch_IsOneStepOfTheHistory_ThatOneUndoTakesBack()
	{
		(CommandRunner runner, UndoHistory history, Level level, UndoCommandSet undoCommands) = Create(author: "agent");

		using (undoCommands)
		{
			CommandBatchResult result = await runner.RunBatchAsync(new CommandBatchRequest([Set(3), Set(7)]), TestContext.CancellationToken);

			Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
			Assert.AreEqual(7, level.Volume);
			Assert.AreSequenceEqual(["Set volume"], [.. history.UndoSteps.Select(step => step.Description)]);
			Assert.AreSequenceEqual(["agent"], history.NextUndo?.Authors ?? []);

			_ = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);

			Assert.AreEqual(0, level.Volume, "One undo took back the whole batch.");
		}
	}

	[TestMethod]
	public async Task AFailedBatch_LeavesTheLevelTheHistoryAndItsRedoListAsTheyWere()
	{
		(CommandRunner runner, UndoHistory history, Level level, UndoCommandSet undoCommands) = Create();

		using (undoCommands)
		{
			_ = await runner.RunAsync(Set(1), TestContext.CancellationToken);
			_ = await runner.RunAsync(Set(2), TestContext.CancellationToken);
			_ = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);

			CommandBatchResult result = await runner.RunBatchAsync(
				new CommandBatchRequest([Set(5), Set(6), Set(-1)]) { Title = "Fade out" },
				TestContext.CancellationToken
			);

			Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
			Assert.AreEqual(2, result.FailedRunIndex);
			Assert.AreEqual(CommandBatchRevertOutcome.Reverted, result.Revert, result.Message);

			Assert.AreEqual(1, level.Volume);
			Assert.AreSequenceEqual(["Set volume"], [.. history.UndoSteps.Select(step => step.Description)]);
			Assert.AreSequenceEqual(["Set volume"], [.. history.RedoSteps.Select(step => step.Description)], "The redo list of the user survived.");
		}
	}

	[TestMethod]
	public async Task APreview_AnswersWhatTheBatchWouldDo_AndKeepsNothing()
	{
		(CommandRunner runner, UndoHistory history, Level level, UndoCommandSet undoCommands) = Create();

		using (undoCommands)
		{
			CommandBatchResult result = await runner.RunBatchAsync(
				new CommandBatchRequest([Set(4), new CommandRunRequest("level.readVolume")]) { Preview = true },
				TestContext.CancellationToken
			);

			Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
			Assert.AreEqual(CommandBatchRevertOutcome.Reverted, result.Revert);
			Assert.AreEqual(4, result.Runs[1].ReadValue<int>());

			Assert.AreEqual(0, level.Volume);
			Assert.IsFalse(history.CanUndo);
			Assert.IsFalse(history.CanRedo);
		}
	}

	[TestMethod]
	public async Task ABatchThatHoldsTheUndoCommand_EndsBeforeTheUndoRuns()
	{
		(CommandRunner runner, UndoHistory history, Level level, UndoCommandSet undoCommands) = Create();

		using (undoCommands)
		{
			_ = await runner.RunAsync(Set(1), TestContext.CancellationToken);

			CommandBatchResult result = await runner.RunBatchAsync(
				new CommandBatchRequest([Set(2), new CommandRunRequest(UndoCommandSet.UndoCommandId)]),
				TestContext.CancellationToken
			);

			Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
			Assert.AreEqual(1, result.FailedRunIndex);
			Assert.AreEqual(1, level.Volume, "The step of the user was not undone, and the batch was taken back.");
			Assert.AreSequenceEqual(["Set volume"], [.. history.UndoSteps.Select(step => step.Description)]);
		}
	}

	[TestMethod]
	public async Task ABatchInsideAnOpenGroup_IsUnavailable_BecauseAnOuterCallOwnsTheStep()
	{
		UndoTracker tracker = new();
		using var undoCommands = new UndoCommandSet(tracker);

		using (tracker.BeginGroup("Outer"))
			Assert.IsNull(undoCommands.BeginBatch("Inner"));

		(CommandRunner runner, _, Level level, UndoCommandSet other) = Create();

		using (other)
		{
			CommandBatchResult result;

			using (other.BeginBatch("Outer step"))
				result = await runner.RunBatchAsync(new CommandBatchRequest([Set(2)]), TestContext.CancellationToken);

			Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
			Assert.AreEqual(0, level.Volume);
		}
	}

	[TestMethod]
	public async Task ABatchInsideAGroupOfSomeoneElse_IsAStepOfItsOwn()
	{
		(CommandRunner runner, UndoHistory history, _, UndoCommandSet undoCommands) = Create(author: "agent");
		Assert.IsTrue(history.TryBeginGroup("Dialog", UndoPlaces.Of("rooms/3"), out UndoGroup? dialog, out _, "ada"));

		using (undoCommands)
		using (dialog)
		{
			CommandBatchResult result = await runner.RunBatchAsync(new CommandBatchRequest([Set(2)]), TestContext.CancellationToken);

			Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
			Assert.AreSequenceEqual(["agent"], history.NextUndo?.Authors ?? []);
		}
	}

	// A batch names no places when it begins, so each command takes its own and throws when somebody holds one.
	[TestMethod]
	public async Task ABatchWhoseCommandFindsItsPlaceTaken_IsTakenBack()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		var level = new Level(history);
		using var undoCommands = new UndoCommandSet(tracker);

		var light = CommandDescriptor.CreateWithoutResult(
			"level.light",
			CommandKind.Action,

			(_, _) =>
			{
				if (!history.TryBeginGroup("Light", UndoPlaces.Of("rooms/3"), out UndoGroup? group, out UndoStep? holder))
					throw new CommandUnavailableException($"Room 3 is in use: '{holder.Description}'.");

				group.Dispose();
				return Task.CompletedTask;
			}
		);

		var runner = new CommandRunner(
			new CommandCatalog([level.CreateSet(UndoPlaces.Of("volume")), light, .. undoCommands.Commands]),
			new CommandRunnerOptions { BeginUndoGroup = undoCommands.BeginGroup, BeginBatchUndo = undoCommands.BeginBatch }
		);

		UndoGroup? drag = null;
		await Task.Run(() => history.TryBeginGroup("Drag", UndoPlaces.Of("rooms/3"), out drag, out _), TestContext.CancellationToken);

		CommandBatchResult result = await runner.RunBatchAsync(
			new CommandBatchRequest([Set(5), new CommandRunRequest("level.light")]),
			TestContext.CancellationToken
		);

		drag?.Dispose();

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, result.Message);
		Assert.AreEqual(CommandBatchRevertOutcome.Reverted, result.Revert);
		Assert.AreEqual(0, level.Volume);
	}

	[TestMethod]
	public void BeginBatch_RefusesAnEmptyTitleOrAuthor()
	{
		using var undoCommands = new UndoCommandSet(new UndoTracker());
		using var ofABlankAuthor = new UndoCommandSet(new UndoTracker(), new UndoCommandOptions { ResolveAuthor = () => " " });

		Assert.ThrowsExactly<ArgumentException>(() => undoCommands.BeginBatch(" "));
		Assert.ThrowsExactly<ArgumentException>(() => ofABlankAuthor.BeginBatch("Step"));
	}

	[TestMethod]
	public async Task TheHandleOfABatch_ThatCannotBeTakenBack_SaysThatTheStepStays()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		using var undoCommands = new UndoCommandSet(tracker);

		ICommandUndoHandle? step = undoCommands.BeginBatch("Locked");

		Assert.IsNotNull(step);

		history.Record(new BlockedEntry());

		CommandUndoRefusedException refused = await Assert.ThrowsExactlyAsync<CommandUndoRefusedException>(
			async () => await step.RevertAsync(TestContext.CancellationToken)
		);

		step.Dispose();

		Assert.AreEqual("Set volume: The level is locked.", refused.Message);
		Assert.AreSequenceEqual(["Locked"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task AFailedBatch_AfterAnEditOfTheUserLanded_KeepsItsStepAndNeverUndoesOverTheEdit()
	{
		(CommandRunner runner, UndoHistory history, Level level, UndoCommandSet undoCommands) = Create(author: "agent");

		using (undoCommands)
		{
			Task<CommandBatchResult> batch = runner.RunBatchAsync(
				new CommandBatchRequest([Set(5), new CommandRunRequest("level.wait"), Set(-1)]) { Title = "Fade out" },
				TestContext.CancellationToken
			);

			await level.WaitStarted.Task.WaitAsync(TestContext.CancellationToken);
			await level.EditAsUserAsync(7);
			level.WaitRelease.SetResult();

			CommandBatchResult result = await batch;

			Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
			Assert.AreEqual(CommandBatchRevertOutcome.Refused, result.Revert);
			Assert.Contains("The batch took none of its changes back, so the document still holds them", result.Message ?? string.Empty);
			Assert.Contains("Another change reached the history", result.Message ?? string.Empty);
			Assert.AreEqual(7, level.Volume, "The revert did not overwrite the edit of the user.");
			Assert.AreSequenceEqual(["User edit", "Fade out"], [.. history.UndoSteps.Select(step => step.Description)]);
		}
	}

	[TestMethod]
	public async Task AFailedBatch_AfterABarrierDroppedPartOfItsStep_TakesBackTheRestAndSaysThatPartStays()
	{
		(CommandRunner runner, UndoHistory history, Level level, UndoCommandSet undoCommands) = Create();

		using (undoCommands)
		{
			Task<CommandBatchResult> batch = runner.RunBatchAsync(
				new CommandBatchRequest([Set(5), new CommandRunRequest("level.wait"), Set(6), Set(-1)]) { Title = "Fade out" },
				TestContext.CancellationToken
			);

			await level.WaitStarted.Task.WaitAsync(TestContext.CancellationToken);
			await InAnotherFlowAsync(() => history.RecordBarrier("the failed undo of \"Move\""));
			level.WaitRelease.SetResult();

			CommandBatchResult result = await batch;

			Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
			Assert.AreEqual(CommandBatchRevertOutcome.Incomplete, result.Revert, "The level still holds the change that the barrier dropped.");
			StringAssert.EndsWith(
				result.Message,
				"The batch could not take back all of its changes, so what it could not take back stays with no step to undo: "
					+ "Part of \"Fade out\" could not be taken back, because a history ended at the failed undo of \"Move\", "
					+ "so the document still holds that part. The rest was taken back."
			);

			Assert.AreEqual(5, level.Volume, "The revert took back the change after the barrier only.");
			Assert.IsFalse(history.CanUndo);
		}
	}

	[TestMethod]
	public async Task AFailedBatch_AfterAClearDroppedItsWholeStep_SaysThatItsChangesStay()
	{
		(CommandRunner runner, UndoHistory history, Level level, UndoCommandSet undoCommands) = Create();

		using (undoCommands)
		{
			Task<CommandBatchResult> batch = runner.RunBatchAsync(
				new CommandBatchRequest([Set(5), new CommandRunRequest("level.wait"), Set(-1)]) { Title = "Fade out" },
				TestContext.CancellationToken
			);

			await level.WaitStarted.Task.WaitAsync(TestContext.CancellationToken);
			await InAnotherFlowAsync(history.Clear);
			level.WaitRelease.SetResult();

			CommandBatchResult result = await batch;

			Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
			Assert.AreEqual(
				CommandBatchRevertOutcome.Incomplete,
				result.Revert,
				"The clear left the change in the level, so nothing was taken back."
			);
			StringAssert.EndsWith(
				result.Message,
				"\"Fade out\" could not be taken back, because a history was cleared, so the document still holds its changes."
			);

			Assert.AreEqual(5, level.Volume);
			Assert.IsFalse(history.CanUndo);
		}
	}

	// The flow of the batch is not copied, so the work does not see its step, as an edit of the user does not.
	private static Task InAnotherFlowAsync(Action action)
	{
		using (ExecutionContext.SuppressFlow())
			return Task.Run(action);
	}
}
