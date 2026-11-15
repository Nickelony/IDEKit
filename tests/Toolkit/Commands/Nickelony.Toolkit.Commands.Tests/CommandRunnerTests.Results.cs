using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	public async Task RunAsync_ACommandThatReturnsNull_CompletesWithAJsonNullValue()
	{
		CommandRunner runner = CreateRunner(
			null,
			CommandDescriptor.Create<string?>("view.title", CommandKind.Query, (_, _) => Task.FromResult<string?>(null))
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.title"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.IsNotNull(result.Value);
		Assert.AreEqual(JsonValueKind.Null, result.Value.Value.ValueKind);
	}

	[TestMethod]
	public async Task RunAsync_ACommandWithoutAResult_CompletesWithNoValue()
	{
		int runs = 0;

		CommandRunner runner = CreateRunner(
			null,

			CommandDescriptor.CreateWithoutResult(
				"window.show",
				CommandKind.Interactive,

				(_, _) =>
				{
					runs++;
					return Task.CompletedTask;
				}
			)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("window.show"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.IsNull(result.Value);
		Assert.AreEqual(1, runs);
	}

	[TestMethod]
	public async Task RunAsync_AnAnswerIsWrittenWithTheRulesOfTheArguments()
	{
		CommandRunner runner = CreateRunner(
			null,

			CommandDescriptor.Create<StatusAnswer>(
				"view.status",
				CommandKind.Query,
				(_, _) => Task.FromResult(new StatusAnswer(TestCommands.Direction.Farthest, new TestCommands.Point(1, 2), null))
			)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.status"));

		Assert.AreEqual("""{"direction":"farthest","origin":{"x":1,"y":2},"note":null}""", result.Value?.GetRawText());
	}

	[TestMethod]
	public async Task RunAsync_AnAnswerIsWrittenWithItsDeclaredType()
	{
		CommandRunner runner = CreateRunner(
			null,
			CommandDescriptor.Create<Shape>("view.shape", CommandKind.Query, (_, _) => Task.FromResult<Shape>(new Circle(2, 9)))
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.shape"));

		// The declared type has one member, so the member that only the runtime type has stays out of the answer.
		Assert.AreEqual("""{"size":2}""", result.Value?.GetRawText());
	}

	[TestMethod]
	public async Task RunAsync_AnAnswerThatCannotBeWritten_ReportsFailedAndStillClosesTheUndoStep()
	{
		var history = new RecordingUndoHistory();

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoGroupFactory = history.Factory },
			CommandDescriptor.Create<Loop>("view.loop", CommandKind.Action, (_, _) => Task.FromResult(new Loop()))
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.loop"));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<JsonException>(result.Exception);
		Assert.AreSequenceEqual(["open view.loop", "close view.loop"], history.Log);
	}

	[TestMethod]
	public async Task RunAsync_AttachmentsOfACompletedRun_TravelWithTheResult()
	{
		byte[] image = [1, 2, 3];

		CommandRunner runner = CreateRunner(
			null,

			CommandDescriptor.Create<int>(
				"view.capture",
				CommandKind.Query,

				(context, _) =>
				{
					context.Attach("viewport.png", "image/png", image);
					return Task.FromResult(image.Length);
				}
			)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.capture"));

		Assert.AreEqual(3, result.Value?.GetInt32());
		Assert.HasCount(1, result.Attachments);
		Assert.AreEqual("viewport.png", result.Attachments[0].Name);
		Assert.AreEqual("image/png", result.Attachments[0].MediaType);
		Assert.AreSequenceEqual(image, result.Attachments[0].Data.ToArray());
	}

	[TestMethod]
	public async Task RunAsync_AttachmentsOfAFailedRun_AreDropped()
	{
		CommandRunner runner = CreateRunner(
			null,

			CommandDescriptor.Create<int>(
				"view.capture",
				CommandKind.Query,

				(context, _) =>
				{
					context.Attach("viewport.png", "image/png", new byte[] { 1 });
					throw new InvalidOperationException("The viewport is gone.");
				}
			)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.capture"));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.IsEmpty(result.Attachments);
	}

	private sealed record StatusAnswer(TestCommands.Direction Direction, TestCommands.Point Origin, string? Note);

	private abstract record Shape(int Size);

	private sealed record Circle(int Size, int Radius) : Shape(Size);

	private sealed class Loop
	{
		public Loop Self => this;
	}
}
