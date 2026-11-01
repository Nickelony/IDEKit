using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	public async Task RunAsync_APreset_RunsItsTargetWithTheFilledInArguments()
	{
		CommandDescriptor rotate = TestCommands.Rotate(() => [1, 2]);
		CommandDescriptor clockwise = CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new TestCommands.RotateRoomsArguments(-1, [5]));

		CommandRunner runner = CreateRunner(null, rotate, clockwise);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual("""{"rooms":[5]}""", result.Value?.GetRawText());
	}

	[TestMethod]
	public async Task RunAsync_APresetThatLeavesTheTargetOut_FallsBackToTheSelectionOfItsTarget()
	{
		CommandDescriptor rotate = TestCommands.Rotate(() => [8]);
		CommandDescriptor clockwise = CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new TestCommands.RotateRoomsArguments(-1));

		CommandRunner runner = CreateRunner(null, clockwise);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise"));

		Assert.AreEqual("""{"rooms":[8]}""", result.Value?.GetRawText());
	}

	[TestMethod]
	public async Task RunAsync_APresetWithNothingSelected_ReportsUnavailableWithTheReasonOfItsTarget()
	{
		CommandDescriptor rotate = TestCommands.Rotate(() => s_noSelection);
		CommandDescriptor clockwise = CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new TestCommands.RotateRoomsArguments(-1));

		CommandRunner runner = CreateRunner(null, clockwise);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise"));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.IsNotNull(result.Message);
		Assert.Contains("No rooms are selected", result.Message);
	}

	[TestMethod]
	public async Task RunAsync_APresetWhoseTargetTheCatalogLacks_StillRuns()
	{
		CommandDescriptor rotate = TestCommands.Rotate(() => s_noSelection);
		CommandDescriptor clockwise = CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new TestCommands.RotateRoomsArguments(-1, [3]));

		CommandRunner runner = CreateRunner(null, clockwise);

		CommandRunResult preset = await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise"));
		CommandRunResult target = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[3]}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, preset.Outcome);
		Assert.AreEqual(CommandRunOutcome.NotFound, target.Outcome);
	}

	[TestMethod]
	[DataRow("""{"quarterTurns":2}""", "quarterTurns")]
	[DataRow("""{"rooms":[1]}""", "rooms")]
	public async Task RunAsync_APresetGivenArguments_ReportsInvalidArgumentsNamingTheFirst(string json, string field)
	{
		CommandDescriptor rotate = TestCommands.Rotate(() => [1]);
		CommandRunner runner = CreateRunner(null, CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new TestCommands.RotateRoomsArguments(-1)));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise", json));
		CommandRunResult empty = await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise", "{}"));

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.IsNotNull(result.Message);
		Assert.Contains(field, result.Message);
		Assert.AreEqual(CommandRunOutcome.Completed, empty.Outcome);
	}

	[TestMethod]
	[DataRow("5")]
	[DataRow("[1,2]")]
	[DataRow("\"x\"")]
	[DataRow("true")]
	public async Task RunAsync_APresetGivenArgumentsThatAreNoObject_ReportsInvalidArgumentsAsACommandWithNoArgumentsDoes(string json)
	{
		var handlerRuns = 0;

		CommandDescriptor rotate = TestCommands.WithHandler(
			"rooms.rotate",
			(_, _, _) =>
			{
				handlerRuns++;

				return Task.FromResult(new TestCommands.RoomList([1]));
			}
		);

		CommandRunner runner = CreateRunner(
			null,
			CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new TestCommands.RotateRoomsArguments(-1)),
			TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1))
		);

		CommandRunResult preset = await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise", json));
		CommandRunResult plain = await runner.RunAsync(TestCommands.Request("view.reset", json));

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, plain.Outcome);
		Assert.AreEqual(CommandRunOutcome.InvalidArguments, preset.Outcome);
		Assert.IsNotNull(preset.Message);
		Assert.Contains("must be a JSON object", preset.Message);
		Assert.AreEqual(0, handlerRuns);
	}

	[TestMethod]
	public async Task RunAsync_APresetGivenAJsonNull_RunsAsWithNoArguments()
	{
		CommandDescriptor rotate = TestCommands.Rotate(() => [1]);
		CommandRunner runner = CreateRunner(null, CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new TestCommands.RotateRoomsArguments(-1, [4])));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise", "null"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual("""{"rooms":[4]}""", result.Value?.GetRawText());
	}

	[TestMethod]
	public async Task RunAsync_APresetOfAnActionCommand_OpensTheUndoStepOfThePreset()
	{
		var history = new RecordingUndoHistory();
		CommandDescriptor rotate = TestCommands.Rotate(() => [1]);
		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },
			CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new TestCommands.RotateRoomsArguments(-1))
		);

		await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise"));

		Assert.AreSequenceEqual(["open rooms.rotateClockwise", "close rooms.rotateClockwise"], history.Log);
	}

	[TestMethod]
	public async Task RunAsync_APresetOfAQuery_OpensNoUndoStep()
	{
		var history = new RecordingUndoHistory();
		CommandDescriptor read = TestCommands.Rotate(() => [1], CommandKind.Query);
		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },
			CommandDescriptor.Preset("rooms.peek", read, new TestCommands.RotateRoomsArguments(0))
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.peek"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.IsEmpty(history.Log);
	}
}
