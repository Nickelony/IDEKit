using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	[DataRow("{}", "quarterTurns", DisplayName = "A missing required value")]
	[DataRow("""{"quarterTurns":"3"}""", "quarterTurns", DisplayName = "A number written as a string")]
	[DataRow("""{"quarterTurns":1.5}""", "quarterTurns", DisplayName = "A fraction for an integer")]
	[DataRow("""{"quarterTurns":null}""", "quarterTurns", DisplayName = "A null for a non-nullable integer")]
	[DataRow("""{"quarterTurns":1,"rooms":[1,"x"]}""", "rooms[1]", DisplayName = "A wrong element of a list")]
	[DataRow("""{"quarterTurns":1,"room":[1]}""", "room", DisplayName = "A misspelled optional name")]
	[DataRow("""{"quarterTurns":1,"rooms":{"a":1}}""", "rooms", DisplayName = "An object for a list")]
	public async Task RunAsync_ArgumentsThatDoNotBind_ReportInvalidArgumentsNamingTheFieldAndNeverStartTheHandler(string json, string field)
	{
		int started = 0;

		CommandRunner runner = CreateRunner(
			null,

			TestCommands.WithHandler(
				"rooms.rotate",

				(_, _, _) =>
				{
					started++;
					return Task.FromResult(new TestCommands.RoomList([]));
				}
			)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", json));

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.IsNotNull(result.Message);
		Assert.Contains(field, result.Message);
		Assert.IsNull(result.Exception);
		Assert.AreEqual(0, started);
	}

	[TestMethod]
	[DataRow("""[1]""", "an array")]
	[DataRow("\"text\"", "a string")]
	[DataRow("5", "a number")]
	[DataRow("true", "a boolean")]
	public async Task RunAsync_ArgumentsThatAreNoObject_ReportInvalidArgumentsSayingWhatTheyAre(string json, string kind)
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => s_noSelection));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", json));

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.IsNotNull(result.Message);
		Assert.Contains("JSON object", result.Message);
		Assert.Contains(kind, result.Message);
	}

	[TestMethod]
	public async Task RunAsync_NamesAreMatchedWithoutRegardToCase()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => s_noSelection));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"QuarterTurns":1,"ROOMS":[3]}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual("""{"rooms":[3]}""", result.Value?.GetRawText());
	}

	[TestMethod]
	public async Task RunAsync_NoArgumentsAtAll_BindsACommandWhoseParametersAllHaveDefaults()
	{
		TestCommands.AllOptionalArguments? seen = null;

		CommandRunner runner = CreateRunner(
			null,

			CommandDescriptor.Create<TestCommands.AllOptionalArguments, int>(
				"view.margin",
				CommandKind.Query,

				(arguments, _, _) =>
				{
					seen = arguments;
					return Task.FromResult(arguments.Margin);
				}
			)
		);

		CommandRunResult none = await runner.RunAsync(TestCommands.Request("view.margin"));
		CommandRunResult jsonNull = await runner.RunAsync(TestCommands.Request("view.margin", "null"));
		CommandRunResult empty = await runner.RunAsync(TestCommands.Request("view.margin", "{}"));

		Assert.AreEqual(CommandRunOutcome.Completed, none.Outcome);
		Assert.AreEqual(CommandRunOutcome.Completed, jsonNull.Outcome);
		Assert.AreEqual(CommandRunOutcome.Completed, empty.Outcome);
		Assert.AreEqual(new TestCommands.AllOptionalArguments(5, null), seen);
		Assert.AreEqual(5, none.Value?.GetInt32());
	}

	[TestMethod]
	public async Task RunAsync_NoArgumentsToACommandWithARequiredValue_ReportsInvalidArguments()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => [1]));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate"));

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.IsNotNull(result.Message);
		Assert.Contains("quarterTurns", result.Message);
	}

	[TestMethod]
	public async Task RunAsync_ACommandWithNoArguments_RejectsAnyMember()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1)));

		CommandRunResult empty = await runner.RunAsync(TestCommands.Request("view.reset", "{}"));
		CommandRunResult extra = await runner.RunAsync(TestCommands.Request("view.reset", """{"zoom":2}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, empty.Outcome);
		Assert.AreEqual(CommandRunOutcome.InvalidArguments, extra.Outcome);
		Assert.IsNotNull(extra.Message);
		Assert.Contains("zoom", extra.Message);
	}

	[TestMethod]
	public async Task RunAsync_EnumsAreStrings_AndANumberOrAnUnknownNameIsRejected()
	{
		TestCommands.Direction? seen = null;

		CommandRunner runner = CreateRunner(
			null,

			CommandDescriptor.Create<DirectionArguments, int>(
				"view.face",
				CommandKind.Action,

				(arguments, _, _) =>
				{
					seen = arguments.Direction;
					return Task.FromResult(0);
				}
			)
		);

		CommandRunResult named = await runner.RunAsync(TestCommands.Request("view.face", """{"direction":"farthest"}"""));
		CommandRunResult number = await runner.RunAsync(TestCommands.Request("view.face", """{"direction":0}"""));
		CommandRunResult unknown = await runner.RunAsync(TestCommands.Request("view.face", """{"direction":"left"}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, named.Outcome);
		Assert.AreEqual(TestCommands.Direction.Farthest, seen);
		Assert.AreEqual(CommandRunOutcome.InvalidArguments, number.Outcome);
		Assert.AreEqual(CommandRunOutcome.InvalidArguments, unknown.Outcome);
		Assert.IsNotNull(unknown.Message);
		Assert.Contains("direction", unknown.Message);
	}

	[TestMethod]
	public async Task RunAsync_ARequestBuiltFromARecord_BindsToTheSameRecord()
	{
		TestCommands.RotateRoomsArguments? seen = null;

		CommandRunner runner = CreateRunner(
			null,

			TestCommands.WithHandler(
				"rooms.rotate",

				(arguments, _, _) =>
				{
					seen = arguments;
					return Task.FromResult(new TestCommands.RoomList([]));
				}
			)
		);

		var sent = new TestCommands.RotateRoomsArguments(-2, [7, 8]);

		CommandRunResult result = await runner.RunAsync(CommandRunRequest.Create("rooms.rotate", sent));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(-2, seen?.QuarterTurns);
		Assert.AreSequenceEqual([7, 8], seen?.Rooms);
	}

	[TestMethod]
	public async Task RunAsync_AnArgumentsRecordThatChecksItsOwnRange_ReportsInvalidArgumentsWithTheReason()
	{
		int handlerRuns = 0;

		CommandRunner runner = CreateRunner(
			null,

			CommandDescriptor.Create<CheckedArguments, int>(
				"view.zoom",
				CommandKind.Action,

				(_, _, _) =>
				{
					handlerRuns++;
					return Task.FromResult(1);
				}
			)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.zoom", """{"percent":900}"""));
		CommandRunResult fine = await runner.RunAsync(TestCommands.Request("view.zoom", """{"percent":50}"""));

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.IsNotNull(result.Message);
		Assert.Contains("Invalid arguments", result.Message);
		Assert.Contains("percent", result.Message);
		Assert.IsNull(result.Exception);
		Assert.AreEqual(CommandRunOutcome.Completed, fine.Outcome);
		Assert.AreEqual(1, handlerRuns);
	}

	[TestMethod]
	public async Task RunAsync_ARequestFromADisposedDocument_StillBinds()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => s_noSelection));
		CommandRunRequest request = TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[2]}""");

		// TestCommands.Request disposes the document it parsed, and the request holds a copy.
		CommandRunResult result = await runner.RunAsync(request);

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
	}

	private sealed record DirectionArguments(TestCommands.Direction Direction);

	private sealed record CheckedArguments(int Percent)
	{
		public int Percent { get; } =
			Percent is >= 10 and <= 400 ? Percent : throw new ArgumentOutOfRangeException(nameof(Percent), "The zoom is 10 to 400 percent.");
	}
}
