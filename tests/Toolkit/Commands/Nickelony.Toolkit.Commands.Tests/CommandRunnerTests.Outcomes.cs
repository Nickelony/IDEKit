using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	public async Task RunAsync_ACommandThatReturns_CompletesWithItsAnswerAsJson()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => s_noSelection));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":-1,"rooms":[12,13]}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual("""{"rooms":[12,13]}""", result.Value?.GetRawText());
		Assert.IsNull(result.Message);
		Assert.IsNull(result.Exception);
		Assert.IsEmpty(result.Attachments);
	}

	[TestMethod]
	public async Task RunAsync_AnIdTheCatalogLacks_ReportsNotFoundNamingTheId()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => s_noSelection));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.spin"));

		Assert.AreEqual(CommandRunOutcome.NotFound, result.Outcome);
		Assert.IsNotNull(result.Message);
		Assert.Contains("rooms.spin", result.Message);
		Assert.IsNull(result.Value);
	}

	[TestMethod]
	public async Task RunAsync_IdsAreComparedOrdinally()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => s_noSelection));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("Rooms.Rotate", """{"quarterTurns":1,"rooms":[1]}"""));

		Assert.AreEqual(CommandRunOutcome.NotFound, result.Outcome);
	}

	[TestMethod]
	public async Task RunAsync_AnOmittedTargetWithASelection_UsesTheSelection()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => [4, 5]));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual("""{"rooms":[4,5]}""", result.Value?.GetRawText());
	}

	[TestMethod]
	public async Task RunAsync_AnExplicitTarget_WinsOverTheSelection()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => [4, 5]));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[9]}"""));

		Assert.AreEqual("""{"rooms":[9]}""", result.Value?.GetRawText());
	}

	[TestMethod]
	public async Task RunAsync_AnOmittedTargetWithNothingSelected_ReportsUnavailableWithTheReason()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => s_noSelection));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.AreEqual("No rooms are selected. Pass 'rooms' or select a room.", result.Message);
		Assert.IsNull(result.Exception);
		Assert.IsNull(result.Value);
	}

	[TestMethod]
	public async Task RunAsync_AHandlerThatThrows_ReportsFailedWithTheExceptionAndItsMessage()
	{
		var failure = new InvalidOperationException("The level is locked.");
		CommandRunner runner = CreateRunner(null, TestCommands.WithHandler("rooms.fail", (_, _, _) => throw failure));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.fail", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreSame(failure, result.Exception);
		Assert.AreEqual("The level is locked.", result.Message);
		Assert.IsNull(result.Value);
	}

	[TestMethod]
	public async Task RunAsync_AHandlerThatThrowsAfterAnAwait_ReportsFailed()
	{
		CommandRunner runner = CreateRunner(
			null,

			TestCommands.WithHandler(
				"rooms.fail",

				async (_, _, _) =>
				{
					await Task.Yield();
					throw new InvalidOperationException("Late failure.");
				}
			)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.fail", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreEqual("Late failure.", result.Message);
	}

	[TestMethod]
	public async Task RunAsync_AHandlerThatReturnsNoTask_ReportsFailed()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.WithHandler("rooms.nothing", (_, _, _) => null!));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.nothing", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<NullReferenceException>(result.Exception);
	}

	[TestMethod]
	public async Task RunAsync_ACatalogThatThrows_ReportsFailedInsteadOfThrowing()
	{
		var runner = new CommandRunner(new ThrowingCatalog());

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("anything"));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreEqual("The catalog is broken.", result.Message);
	}

	[TestMethod]
	public async Task RunAsync_AnInteractiveCommand_RunsLikeAnyOther()
	{
		int runs = 0;

		CommandRunner runner = CreateRunner(
			null,

			TestCommands.Parameterless(
				"window.show",

				(_, _) =>
				{
					runs++;
					return Task.FromResult(7);
				},

				CommandKind.Interactive
			)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("window.show"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(1, runs);
		Assert.AreEqual(7, result.Value?.GetInt32());
	}

	[TestMethod]
	public async Task RunAsync_ACatalogThatLosesTheCommandMidRun_LetsTheRunFinish()
	{
		var gate = new TaskCompletionSource();

		var catalog = new MutableCatalog(
			TestCommands.Parameterless(
				"long.run",

				async (_, _) =>
				{
					await gate.Task;
					return 3;
				}
			)
		);

		var runner = new CommandRunner(catalog);

		Task<CommandRunResult> pending = runner.RunAsync(TestCommands.Request("long.run"));

		catalog.Clear();
		gate.SetResult();

		CommandRunResult result = await pending;

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(3, result.Value?.GetInt32());
		Assert.AreEqual(CommandRunOutcome.NotFound, (await runner.RunAsync(TestCommands.Request("long.run"))).Outcome);
	}

	private sealed class ThrowingCatalog : ICommandCatalog
	{
		public IReadOnlyList<CommandDescriptor> Descriptors => [];

		public bool TryGetDescriptor(string id, [NotNullWhen(true)] out CommandDescriptor? descriptor) =>
			throw new InvalidOperationException("The catalog is broken.");
	}

	private sealed class MutableCatalog(CommandDescriptor descriptor) : ICommandCatalog
	{
		private CommandDescriptor? _descriptor = descriptor;

		public IReadOnlyList<CommandDescriptor> Descriptors => _descriptor is null ? [] : [_descriptor];

		public void Clear() => _descriptor = null;

		public bool TryGetDescriptor(string id, [NotNullWhen(true)] out CommandDescriptor? found)
		{
			found = _descriptor is { } current && current.Id == id ? current : null;
			return found is not null;
		}
	}
}
