namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>
/// Records a session through <see cref="CommandRunner.CommandRunCompleted"/>, prints each request
/// to its text form, parses it back and runs it against a fresh catalog. The replayed run has the same outcome,
/// value and message. The exception of a failed run and the attachments of a run have no text form, so a replay
/// builds its own: the test compares the type of the exception and the name and media type of each attachment,
/// and not their identity or their bytes.
/// </summary>
[TestClass]
public sealed class CommandReplayScenarioTests
{
	private sealed class Level
	{
		public IReadOnlyList<int> Selection { get; set; } = [];
		public int CaptureSeed { get; init; }
	}

	private sealed record NoteArguments(string Text);

	private static CommandRunner CreateRunner(Level level)
	{
		CommandDescriptor rotate = TestCommands.Rotate(() => level.Selection);

		return new CommandRunner(
			new CommandCatalog([
				rotate,
				CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new TestCommands.RotateRoomsArguments(-1)),
				TestCommands.WithHandler("rooms.lock", (_, _, _) => throw new InvalidOperationException("The level is locked.")),

				CommandDescriptor.Create<NoteArguments, NoteArguments>(
					"notes.add",
					CommandKind.Action,
					(arguments, _, _) => Task.FromResult(arguments)
				),

				CommandDescriptor.Create<int>(
					"view.capture",
					CommandKind.Query,

					(context, _) =>
					{
						context.Attach("viewport.png", "image/png", new[] { (byte)level.CaptureSeed });
						return Task.FromResult(3);
					}
				),
			])
		);
	}

	// The selection each request meets, because a command that falls back to the selection answers by it.
	private static (IReadOnlyList<int> Selection, CommandRunRequest Request)[] Session()
	{
		return
		[
			([4, 5], TestCommands.Request("rooms.rotate", """{"quarterTurns":1}""")),
			([], TestCommands.Request("rooms.rotate", """{"quarterTurns":1}""")),
			([], TestCommands.Request("rooms.rotate", """{"quarterTurns":-1,"rooms":[12,13]}""")),
			([8], TestCommands.Request("rooms.rotateClockwise")),
			([], TestCommands.Request("rooms.rotateClockwise")),
			([1], TestCommands.Request("rooms.lock", """{"quarterTurns":1}""")),
			([1], TestCommands.Request("rooms.missing", """{"a":1}""")),
			([1], TestCommands.Request("rooms.rotate", """{"quarterTurns":"x"}""")),
			([1], TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"room":[2]}""")),
			([1], TestCommands.Request("view.capture")),

			(
				[1],

				CommandRunRequest.Create(
					"notes.add",
					new NoteArguments("line1\nline2 \"quoted\" and  spaces\tPoki" + (char)0xF3 + "j " + (char)0x2028 + " {\"x\":[1,2]}")
				)
			),
		];
	}

	[TestMethod]
	public async Task ARecordedSession_ReplaysFromItsTextFormToTheSameResults()
	{
		var original = new Level { CaptureSeed = 7 };
		CommandRunner recorder = CreateRunner(original);
		var recorded = new RecordingCommandRunCompletedLog(recorder);

		foreach ((IReadOnlyList<int> selection, CommandRunRequest request) in Session())
		{
			original.Selection = selection;
			await recorder.RunAsync(request);
		}

		// The replay meets a fresh catalog whose capture differs, so a replay that merely copied results would show it.
		var fresh = new Level { CaptureSeed = 99 };
		CommandRunner replayer = CreateRunner(fresh);
		var replayed = new RecordingCommandRunCompletedLog(replayer);

		(IReadOnlyList<int> Selection, CommandRunRequest Request)[] session = Session();

		Assert.HasCount(session.Length, recorded.Entries);

		for (int index = 0; index < session.Length; index++)
		{
			RecordingCommandRunCompletedLog.Entry entry = recorded.Entries[index];
			string text = entry.Request.ToString();

			Assert.IsFalse(text.Contains('\n') || text.Contains('\r'), $"Step {index}: a printed request is one line: {text}");
			Assert.IsTrue(CommandRunRequest.TryParse(text, out CommandRunRequest? parsed, out string? error), $"Step {index}: {error}");
			Assert.AreEqual(entry.Request, parsed, $"Step {index}: the parsed request is the recorded one.");

			fresh.Selection = session[index].Selection;

			CommandRunResult replay = await replayer.RunAsync(parsed);

			AssertSameResult(entry.Result, replay, $"Step {index} ({text})");
		}

		Assert.HasCount(session.Length, replayed.Entries);

		Assert.AreSequenceEqual(
			recorded.Entries.Select(entry => entry.Request.ToString()),
			replayed.Entries.Select(entry => entry.Request.ToString())
		);
	}

	[TestMethod]
	public async Task TheSessionCoversEveryOutcomeThatTheTextFormCanReplay()
	{
		var level = new Level();
		CommandRunner runner = CreateRunner(level);
		var log = new RecordingCommandRunCompletedLog(runner);

		foreach ((IReadOnlyList<int> selection, CommandRunRequest request) in Session())
		{
			level.Selection = selection;
			await runner.RunAsync(request);
		}

		HashSet<CommandRunOutcome> seen = [.. log.Entries.Select(entry => entry.Result.Outcome)];

		Assert.IsTrue(
			seen.SetEquals([
				CommandRunOutcome.Completed,
				CommandRunOutcome.Unavailable,
				CommandRunOutcome.NotFound,
				CommandRunOutcome.InvalidArguments,
				CommandRunOutcome.Failed,
			]),

			"The session must replay a completed, an unavailable, a missing, an invalid and a failed run."
		);
	}

	[TestMethod]
	public async Task AReplayRebuildsTheExceptionAndTheAttachmentsInsteadOfCopyingThem()
	{
		var original = new Level { CaptureSeed = 7 };
		var fresh = new Level { CaptureSeed = 99 };

		CommandRunner recorder = CreateRunner(original);
		CommandRunner replayer = CreateRunner(fresh);

		CommandRunResult failed = await recorder.RunAsync(TestCommands.Request("rooms.lock", """{"quarterTurns":1}"""));
		Assert.IsTrue(CommandRunRequest.TryParse("""rooms.lock {"quarterTurns":1}""", out CommandRunRequest? lockRequest, out _));

		CommandRunResult failedAgain = await replayer.RunAsync(lockRequest);

		CommandRunResult captured = await recorder.RunAsync(TestCommands.Request("view.capture"));
		CommandRunResult capturedAgain = await replayer.RunAsync(TestCommands.Request("view.capture"));

		Assert.AreNotSame(failed.Exception, failedAgain.Exception);
		Assert.AreEqual(failed.Exception?.GetType(), failedAgain.Exception?.GetType());
		Assert.AreEqual(captured.Attachments[0].Name, capturedAgain.Attachments[0].Name);
		Assert.AreEqual(captured.Attachments[0].MediaType, capturedAgain.Attachments[0].MediaType);
		Assert.AreNotEqual(captured.Attachments[0].Data.ToArray()[0], capturedAgain.Attachments[0].Data.ToArray()[0]);
	}

	[TestMethod]
	public async Task ARecordedLogOfOneLinePerRequest_ReplaysLineByLine()
	{
		var original = new Level();
		CommandRunner recorder = CreateRunner(original);
		var recorded = new RecordingCommandRunCompletedLog(recorder);

		foreach ((IReadOnlyList<int> selection, CommandRunRequest request) in Session())
		{
			original.Selection = selection;
			await recorder.RunAsync(request);
		}

		// A macro file or an audit log: one request per line.
		string log = string.Join('\n', recorded.Entries.Select(entry => entry.Request.ToString()));
		string[] lines = log.Split('\n');

		Assert.HasCount(Session().Length, lines);

		for (int index = 0; index < lines.Length; index++)
		{
			Assert.IsTrue(CommandRunRequest.TryParse(lines[index], out CommandRunRequest? parsed, out string? error), $"Line {index}: {error}");
			Assert.AreEqual(recorded.Entries[index].Request, parsed);
		}
	}

	private static void AssertSameResult(CommandRunResult expected, CommandRunResult actual, string step)
	{
		Assert.AreEqual(expected.Outcome, actual.Outcome, step);
		Assert.AreEqual(expected.Value?.GetRawText(), actual.Value?.GetRawText(), step);
		Assert.AreEqual(expected.Message, actual.Message, step);
		Assert.AreEqual(expected.Exception?.GetType(), actual.Exception?.GetType(), step);
		Assert.HasCount(expected.Attachments.Count, actual.Attachments, step);

		for (int index = 0; index < expected.Attachments.Count; index++)
		{
			Assert.AreEqual(expected.Attachments[index].Name, actual.Attachments[index].Name, step);
			Assert.AreEqual(expected.Attachments[index].MediaType, actual.Attachments[index].MediaType, step);
		}
	}
}
