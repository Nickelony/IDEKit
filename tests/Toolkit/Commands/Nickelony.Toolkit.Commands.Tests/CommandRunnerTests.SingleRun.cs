using Nickelony.Toolkit.Commands.Testing;

namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	// A single-run command whose handler waits on a gate, so a test decides when the first run ends.
	private static CommandDescriptor GatedBuild(TaskCompletionSource gate, Action? onStart = null)
	{
		return CommandDescriptor
			.Create<int>(
				"level.build",
				CommandKind.Action,

				async (_, _) =>
				{
					onStart?.Invoke();
					await gate.Task;

					return 1;
				}
			)
			.WithTitle("Build level")
			.WithSingleRun();
	}

	[TestMethod]
	public async Task RunAsync_ASecondRunOfASingleRunCommand_EndsUnavailableAndStartsNoHandler()
	{
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		int starts = 0;

		CommandRunner runner = CreateRunner(null, GatedBuild(gate, () => starts++));

		Task<CommandRunResult> first = runner.RunAsync(TestCommands.Request("level.build"));
		CommandRunResult second = await runner.RunAsync(TestCommands.Request("level.build"));

		Assert.AreEqual(CommandRunOutcome.Unavailable, second.Outcome);
		Assert.AreEqual("'Build level' is already running.", second.Message);
		Assert.AreEqual(1, starts);

		gate.SetResult();

		Assert.AreEqual(CommandRunOutcome.Completed, (await first).Outcome);
	}

	[TestMethod]
	public async Task RunAsync_ASingleRunCommandThatHasEnded_RunsAgain()
	{
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		CommandRunner runner = CreateRunner(null, GatedBuild(gate));

		Task<CommandRunResult> first = runner.RunAsync(TestCommands.Request("level.build"));

		gate.SetResult();
		await first;

		CommandRunResult again = await runner.RunAsync(TestCommands.Request("level.build"));

		Assert.AreEqual(CommandRunOutcome.Completed, again.Outcome);
	}

	[TestMethod]
	public async Task RunAsync_ASingleRunCommandThatFailed_RunsAgain()
	{
		int runs = 0;

		CommandDescriptor flaky = CommandDescriptor
			.Create<int>(
				"level.build",
				CommandKind.Action,

				(_, _) =>
				{
					runs++;
					return runs == 1 ? throw new InvalidOperationException("The disk is full.") : Task.FromResult(1);
				}
			)
			.WithSingleRun();

		CommandRunner runner = CreateRunner(null, flaky);

		CommandRunResult failed = await runner.RunAsync(TestCommands.Request("level.build"));
		CommandRunResult again = await runner.RunAsync(TestCommands.Request("level.build"));

		Assert.AreEqual(CommandRunOutcome.Failed, failed.Outcome);
		Assert.AreEqual(CommandRunOutcome.Completed, again.Outcome);
	}

	[TestMethod]
	public async Task RunAsync_ASingleRunCommandThatIsCanceled_RunsAgain()
	{
		using var cancellation = new CancellationTokenSource();
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		CommandDescriptor waiting = CommandDescriptor
			.Create<int>(
				"level.build",
				CommandKind.Action,

				async (_, cancellationToken) =>
				{
					await gate.Task.WaitAsync(cancellationToken);
					return 1;
				}
			)
			.WithSingleRun();

		CommandRunner runner = CreateRunner(null, waiting);

		Task<CommandRunResult> first = runner.RunAsync(TestCommands.Request("level.build"), cancellation.Token);

		await cancellation.CancelAsync();

		Assert.AreEqual(CommandRunOutcome.Canceled, (await first).Outcome);

		gate.SetResult();

		Assert.AreEqual(CommandRunOutcome.Completed, (await runner.RunAsync(TestCommands.Request("level.build"))).Outcome);
	}

	[TestMethod]
	public async Task RunAsync_TwoSingleRunCommands_RunAtOnce()
	{
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		CommandDescriptor other = TestCommands.Parameterless("level.export", (_, _) => Task.FromResult(2)).WithSingleRun();
		CommandRunner runner = CreateRunner(null, GatedBuild(gate), other);

		Task<CommandRunResult> build = runner.RunAsync(TestCommands.Request("level.build"));
		CommandRunResult export = await runner.RunAsync(TestCommands.Request("level.export"));

		Assert.AreEqual(CommandRunOutcome.Completed, export.Outcome);

		gate.SetResult();
		await build;
	}

	[TestMethod]
	public async Task RunAsync_ACommandThatIsNotSingleRun_RunsTwiceAtOnce()
	{
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		var overlapping = CommandDescriptor.Create<int>(
			"level.build",
			CommandKind.Action,

			async (_, _) =>
			{
				await gate.Task;
				return 1;
			}
		);

		CommandRunner runner = CreateRunner(null, overlapping);

		Task<CommandRunResult> first = runner.RunAsync(TestCommands.Request("level.build"));
		Task<CommandRunResult> second = runner.RunAsync(TestCommands.Request("level.build"));

		gate.SetResult();

		Assert.AreEqual(CommandRunOutcome.Completed, (await first).Outcome);
		Assert.AreEqual(CommandRunOutcome.Completed, (await second).Outcome);
	}

	[TestMethod]
	public async Task RunAsync_ARunUnderAFormerId_CountsAsARunOfTheCommand()
	{
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		CommandRunner runner = CreateRunner(null, GatedBuild(gate).WithFormerIds("level.compile"));

		Task<CommandRunResult> first = runner.RunAsync(TestCommands.Request("level.build"));
		CommandRunResult second = await runner.RunAsync(TestCommands.Request("level.compile"));

		Assert.AreEqual(CommandRunOutcome.Unavailable, second.Outcome);

		gate.SetResult();
		await first;
	}

	[TestMethod]
	public async Task RunAsync_ASubscriberOfCommandRunCompleted_CanStartTheSingleRunCommandAgain()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Parameterless("level.build", (_, _) => Task.FromResult(1)).WithSingleRun());
		CommandRunResult? inside = null;
		bool restarted = false;

		runner.CommandRunCompleted += (_, e) =>
		{
			if (restarted)
				return;

			restarted = true;
			inside = runner.RunAsync(e.Request).GetAwaiter().GetResult();
		};

		await runner.RunAsync(TestCommands.Request("level.build"));

		Assert.AreEqual(CommandRunOutcome.Completed, inside?.Outcome);
	}

	[TestMethod]
	public async Task GetUnavailableReason_WhileASingleRunCommandRuns_SaysSoAndCanRunIsFalse()
	{
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		CommandRunner runner = CreateRunner(null, GatedBuild(gate));

		Assert.IsNull(runner.GetUnavailableReason("level.build"));
		Assert.IsTrue(runner.CanRun("level.build"));

		Task<CommandRunResult> first = runner.RunAsync(TestCommands.Request("level.build"));

		Assert.AreEqual("'Build level' is already running.", runner.GetUnavailableReason("level.build"));
		Assert.IsFalse(runner.CanRun("level.build"));

		gate.SetResult();
		await first;

		Assert.IsNull(runner.GetUnavailableReason("level.build"));
		Assert.IsTrue(runner.CanRun("level.build"));
	}

	[TestMethod]
	public async Task RaiseCommandStateChanged_IsRaisedWhenASingleRunCommandStartsAndWhenItEnds()
	{
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		CommandRunner runner = CreateRunner(null, GatedBuild(gate));
		List<(string? CommandId, bool CanRun)> raised = [];

		runner.CommandStateChanged += (_, e) => raised.Add((e.CommandId, runner.CanRun("level.build")));

		Task<CommandRunResult> first = runner.RunAsync(TestCommands.Request("level.build"));

		Assert.AreSequenceEqual([("level.build", false)], raised);

		gate.SetResult();
		await first;

		Assert.AreSequenceEqual([("level.build", false), ("level.build", true)], raised);
	}

	[TestMethod]
	public void GetUnavailableReason_ACommandTheCatalogLacks_IsNull()
	{
		CommandRunner runner = CreateRunner(options: null);
		Assert.IsNull(runner.GetUnavailableReason("view.missing"));
	}

	[TestMethod]
	public void GetUnavailableReason_NullId_Throws()
	{
		CommandRunner runner = CreateRunner(options: null);
		Assert.ThrowsExactly<ArgumentNullException>(() => runner.GetUnavailableReason(null!));
	}

	[TestMethod]
	public void GetUnavailableReason_IsTheReasonOfTheAvailabilityCheck_AndACheckThatThrowsIsNull()
	{
		string? reason = "Open a document first.";

		CommandRunner runner = CreateRunner(
			null,
			Margin(() => reason),

			TestCommands
				.Parameterless("view.padding", (_, _) => Task.FromResult(1))
				.WithAvailability(() => throw new InvalidOperationException("The selection is gone."))
		);

		Assert.AreEqual("Open a document first.", runner.GetUnavailableReason("view.margin"));
		Assert.IsNull(runner.GetUnavailableReason("view.padding"));

		reason = null;

		Assert.IsNull(runner.GetUnavailableReason("view.margin"));
	}
}
