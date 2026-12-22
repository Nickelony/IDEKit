using System.Text.Json;
using System.Text.Json.Serialization;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.Undo.Commands.Tests;

[TestClass]
public sealed class UndoCommandSetTests
{
	private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web)
	{
		Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
	};

	public required TestContext TestContext { get; set; }

	private static IUndoEntry Entry(string description, List<string> log, string? place = null)
	{
		return UndoEntryFactory.Create(
			description,
			() => log.Add($"undo {description}"),
			() => log.Add($"redo {description}"),
			place is null ? null : UndoPlaces.Of(place)
		);
	}

	private static CommandDescriptor Command(string id, string title) =>
		CommandDescriptor.CreateWithoutResult(id, CommandKind.Action, (_, _) => Task.CompletedTask).WithTitle(title);

	private static CommandRunner CreateRunner(UndoCommandSet undoCommands, IEnumerable<CommandDescriptor>? extra = null)
	{
		var runner = new CommandRunner(
			new CommandCatalog([.. extra ?? [], .. undoCommands.Commands]),
			new CommandRunnerOptions { BeginUndoGroup = undoCommands.BeginGroup }
		);

		undoCommands.Attach(runner);

		return runner;
	}

	[TestMethod]
	public void Commands_HaveTheIdsOfTheSet_AndAreUnavailableWithoutAnActiveHistory()
	{
		using var undoCommands = new UndoCommandSet(new UndoTracker());

		Assert.AreSequenceEqual([UndoCommandSet.UndoCommandId, UndoCommandSet.RedoCommandId], undoCommands.Commands.Select(command => command.Id));
		Assert.AreEqual("Nothing to undo", undoCommands.Commands[0].GetUnavailableReason());
		Assert.AreEqual("Nothing to redo", undoCommands.Commands[1].GetUnavailableReason());
	}

	[TestMethod]
	public void TheTitles_NameTheNextStepOfTheActiveHistory()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		using var undoCommands = new UndoCommandSet(tracker);

		tracker.ActiveHistory = history;
		history.Record(Entry("Rename symbol", log));

		Assert.AreEqual("Undo Rename symbol", undoCommands.Commands[0].GetContextTitle());
		Assert.IsNull(undoCommands.Commands[0].GetUnavailableReason());
		Assert.AreEqual("Nothing to redo", undoCommands.Commands[1].GetUnavailableReason());
		Assert.IsNull(undoCommands.Commands[1].GetContextTitle());
	}

	[TestMethod]
	public async Task UndoAndRedo_RunTheActiveHistory_AndAnswerInData()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		using var undoCommands = new UndoCommandSet(tracker);
		CommandRunner runner = CreateRunner(undoCommands);

		tracker.ActiveHistory = history;
		history.Record(Entry("Mute", log));

		CommandRunResult undone = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);

		Assert.AreEqual(CommandRunOutcome.Completed, undone.Outcome, undone.Message);

		UndoCommandResult? answer = undone.Value?.Deserialize<UndoCommandResult>(s_json);

		Assert.AreEqual(UndoOutcome.Applied, answer?.Outcome);
		Assert.AreEqual("Mute", answer?.Description);

		Assert.AreSequenceEqual(["undo Mute"], log);
		Assert.AreEqual("Redo Mute", undoCommands.Commands[1].GetContextTitle());

		CommandRunResult redone = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.RedoCommandId), TestContext.CancellationToken);

		Assert.AreEqual(CommandRunOutcome.Completed, redone.Outcome, redone.Message);
		Assert.AreSequenceEqual(["undo Mute", "redo Mute"], log);
	}

	[TestMethod]
	public async Task ARefusedUndo_ComesBackAsTheAnswer_WithTheBlockingStep()
	{
		UndoTracker tracker = new();

		UndoHistory first = tracker.CreateHistory("a.lua");
		UndoHistory second = tracker.CreateHistory("b.lua");

		List<string> log = [];

		using (tracker.BeginGroup("Rename symbol"))
		{
			first.Record(Entry("here", log));
			second.Record(Entry("there", log));
		}

		second.Record(Entry("Typing", log));

		using var undoCommands = new UndoCommandSet(tracker);
		CommandRunner runner = CreateRunner(undoCommands);

		tracker.ActiveHistory = first;

		CommandRunResult result = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);

		Assert.Contains("refused", result.Value?.GetRawText()!);
		Assert.Contains("Typing", result.Value?.GetRawText()!);

		Assert.IsTrue(first.CanUndo);
	}

	[TestMethod]
	public async Task AFailedUndo_EndsTheRunAsFailed()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		history.Record(UndoEntryFactory.Create("Broken", () => throw new InvalidOperationException("disk gone"), () => { }));

		using var undoCommands = new UndoCommandSet(tracker);
		CommandRunner runner = CreateRunner(undoCommands);

		tracker.ActiveHistory = history;

		CommandRunResult result = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.Contains("disk gone", result.Message!);
	}

	[TestMethod]
	public async Task ACanceledUndo_EndsTheRunAsCanceled()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		history.Record(Entry("Mute", log));

		using var undoCommands = new UndoCommandSet(tracker);
		CommandRunner runner = CreateRunner(undoCommands);

		tracker.ActiveHistory = history;

		using CancellationTokenSource source = new();
		await source.CancelAsync();

		CommandRunResult result = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), source.Token);

		Assert.AreEqual(CommandRunOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(log);
	}

	[TestMethod]
	public async Task ACommandRun_RecordsEveryEntryOfTheRunAsOneStepNamedByItsTitle()
	{
		UndoTracker tracker = new();

		UndoHistory first = tracker.CreateHistory("a.lua");
		UndoHistory second = tracker.CreateHistory("b.lua");

		List<string> log = [];

		CommandDescriptor rename = CommandDescriptor
			.CreateWithoutResult(
				"edit.rename",
				CommandKind.Action,

				(_, _) =>
				{
					first.Record(Entry("here", log));
					second.Record(Entry("there", log));

					return Task.CompletedTask;
				}
			)
			.WithTitle("Rename symbol");

		using var undoCommands = new UndoCommandSet(tracker);
		CommandRunner runner = CreateRunner(undoCommands, [rename]);

		CommandRunResult ran = await runner.RunAsync(new CommandRunRequest("edit.rename"), TestContext.CancellationToken);

		Assert.AreEqual(CommandRunOutcome.Completed, ran.Outcome, ran.Message);

		Assert.AreSequenceEqual(["Rename symbol"], [.. first.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Rename symbol"], [.. second.UndoSteps.Select(step => step.Description)]);

		tracker.ActiveHistory = first;

		_ = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);

		Assert.AreSequenceEqual(["undo there", "undo here"], log);
	}

	[TestMethod]
	public async Task TheUndoAndRedoCommands_RecordNothingThemselves()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		history.Record(Entry("Mute", []));

		using var undoCommands = new UndoCommandSet(tracker);
		CommandRunner runner = CreateRunner(undoCommands);

		tracker.ActiveHistory = history;

		_ = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);

		Assert.IsFalse(history.CanUndo);
		Assert.AreSequenceEqual(["Mute"], [.. history.RedoSteps.Select(step => step.Description)]);

		Assert.IsNull(undoCommands.BeginGroup(undoCommands.Commands[0]));
		Assert.IsNull(undoCommands.BeginGroup(undoCommands.Commands[1]));
	}

	[TestMethod]
	public async Task ACommandRunUnderAnAuthor_RecordsAStepOfThatAuthor_AndTheUndoAnswerNamesIt()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		CommandDescriptor mute = CommandDescriptor
			.CreateWithoutResult(
				"audio.mute",
				CommandKind.Action,

				(_, _) =>
				{
					history.Record(Entry("volume", log));
					return Task.CompletedTask;
				}
			)
			.WithTitle("Mute");

		using var undoCommands = new UndoCommandSet(tracker);

		var runner = new CommandRunner(
			new CommandCatalog([mute, .. undoCommands.Commands]),
			new CommandRunnerOptions { BeginUndoGroup = descriptor => undoCommands.BeginGroup(descriptor, "assistant") }
		);

		undoCommands.Attach(runner);
		tracker.ActiveHistory = history;

		CommandRunResult ran = await runner.RunAsync(new CommandRunRequest("audio.mute"), TestContext.CancellationToken);

		Assert.AreEqual(CommandRunOutcome.Completed, ran.Outcome, ran.Message);
		Assert.AreSequenceEqual(["assistant"], history.NextUndo?.Authors ?? []);

		CommandRunResult undone = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);
		UndoCommandResult? answer = undone.Value?.Deserialize<UndoCommandResult>(s_json);

		Assert.AreEqual(UndoOutcome.Applied, answer?.Outcome);
		Assert.AreEqual("Mute", answer?.Description);
		Assert.AreSequenceEqual(["assistant"], answer?.Authors ?? []);
		Assert.IsNull(undoCommands.BeginGroup(undoCommands.Commands[0], "assistant"));
	}

	[TestMethod]
	public async Task TheCommandsOfAnAuthor_ActOnTheStepsOfThatAuthor()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];
		string author = "ada";

		using var undoCommands = new UndoCommandSet(tracker, new UndoCommandOptions { ResolveAuthor = () => author });
		CommandRunner runner = CreateRunner(undoCommands);

		using (undoCommands.BeginGroup(Command("audio.mute", "Mute")))
			history.Record(Entry("volume", log, "audio"));

		author = "grace";

		using (undoCommands.BeginGroup(Command("walls.paint", "Paint")))
			history.Record(Entry("paint", log, "walls"));

		tracker.ActiveHistory = history;
		author = "ada";

		Assert.AreEqual("Undo Mute", undoCommands.Commands[0].GetContextTitle());

		CommandRunResult undone = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);
		UndoCommandResult? answer = undone.Value?.Deserialize<UndoCommandResult>(s_json);

		Assert.AreEqual(UndoOutcome.Applied, answer?.Outcome, answer?.Message);
		Assert.AreEqual("Mute", answer?.Description);
		Assert.AreSequenceEqual(["ada"], answer?.Authors ?? []);
		Assert.AreSequenceEqual(["undo volume"], log);

		Assert.IsNotNull(runner.GetUnavailableReason(UndoCommandSet.UndoCommandId), "The step of the other author is no step of ada.");
		Assert.IsNull(runner.GetUnavailableReason(UndoCommandSet.RedoCommandId));

		author = "grace";

		Assert.IsNull(runner.GetUnavailableReason(UndoCommandSet.UndoCommandId));
		Assert.IsNotNull(runner.GetUnavailableReason(UndoCommandSet.RedoCommandId));
	}

	[TestMethod]
	public async Task AnUndoThatTheStepOfAnotherAuthorBlocks_NamesTheStepAndTheAuthor()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		using var undoCommands = new UndoCommandSet(tracker, new UndoCommandOptions { ResolveAuthor = () => "ada" });
		CommandRunner runner = CreateRunner(undoCommands);

		using (tracker.BeginGroup("Raise", "ada"))
			history.Record(Entry("raise", log, "floor"));

		using (tracker.BeginGroup("Paint", "grace"))
			history.Record(Entry("paint", log, "floor"));

		tracker.ActiveHistory = history;

		CommandRunResult undone = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);
		UndoCommandResult? answer = undone.Value?.Deserialize<UndoCommandResult>(s_json);

		Assert.AreEqual(CommandRunOutcome.Completed, undone.Outcome, undone.Message);
		Assert.AreEqual(UndoOutcome.Refused, answer?.Outcome);
		Assert.AreEqual("Paint", answer?.BlockingDescription);
		Assert.AreSequenceEqual(["grace"], answer?.BlockingAuthors ?? []);
		Assert.IsEmpty(log);
	}

	[TestMethod]
	public void TheGroupOfACommand_IsNamedByItsTitleWithoutATrailingEllipsis()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		using var undoCommands = new UndoCommandSet(tracker);

		CommandDescriptor rename = CommandDescriptor
			.CreateWithoutResult("edit.rename", CommandKind.Action, (context, cancellationToken) => Task.CompletedTask)
			.WithTitle("Rename symbol...");

		var untitled = CommandDescriptor.CreateWithoutResult("edit.untitled", CommandKind.Action, (context, cancellationToken) => Task.CompletedTask);

		using (undoCommands.BeginGroup(rename))
			history.Record(Entry("child", []));

		using (undoCommands.BeginGroup(untitled))
			history.Record(Entry("child", []));

		Assert.AreSequenceEqual(["edit.untitled", "Rename symbol"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public void ManyChangesOfTheHistory_NotifyTheRunnerOncePerTurnOfTheDispatcher()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		QueueingDispatcher dispatcher = new();

		using var undoCommands = new UndoCommandSet(tracker, new UndoCommandOptions { Dispatcher = dispatcher });
		CommandRunner runner = CreateRunner(undoCommands);

		List<string?> notified = [];

		runner.CommandStateChanged += (_, e) => notified.Add(e.CommandId);

		tracker.ActiveHistory = history;

		for (int index = 0; index < 5; index++)
			history.Record(Entry($"Typing {index}", []));

		Assert.IsEmpty(notified);

		dispatcher.RunQueued();

		Assert.AreSequenceEqual([UndoCommandSet.UndoCommandId, UndoCommandSet.RedoCommandId], notified);
	}

	[TestMethod]
	public async Task AnUndoOptionOfTheHost_RunsInsteadOfTheHistory()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		history.Record(Entry("Mute", log));

		using var undoCommands = new UndoCommandSet(
			tracker,

			new UndoCommandOptions
			{
				UndoAsync = async (target, cancellationToken) =>
				{
					log.Add("prepare");
					return await target.UndoAsync(cancellationToken);
				},
			}
		);

		CommandRunner runner = CreateRunner(undoCommands);

		tracker.ActiveHistory = history;

		_ = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);

		Assert.AreSequenceEqual(["prepare", "undo Mute"], log);
	}

	[TestMethod]
	public async Task AnUndoableCommand_RecordsItsEntryInTheGroupOfTheRun_AndAnswersTheResult()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		CommandDescriptor mute = UndoableCommandFactory
			.Create<MuteArguments, string>(
				id: "audio.mute",
				kind: CommandKind.Action,
				history,
				handlerAsync: (_, _, _) => Task.FromResult(new UndoableAnswer<string>("muted", Entry("Set volume", log)))
			)
			.WithTitle("Mute");

		using var undoCommands = new UndoCommandSet(tracker);
		CommandRunner runner = CreateRunner(undoCommands, [mute]);

		CommandRunResult ran = await runner.RunAsync(new CommandRunRequest("audio.mute"), TestContext.CancellationToken);

		Assert.AreEqual(CommandRunOutcome.Completed, ran.Outcome, ran.Message);
		Assert.Contains("muted", ran.Value?.GetRawText()!);
		Assert.AreSequenceEqual(["Mute"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	public sealed record MuteArguments;

	private sealed class QueueingDispatcher : IUiDispatcher
	{
		private readonly Queue<Action> _queued = [];

		public bool CheckAccess() => true;

		public void VerifyAccess() { }

		public void Invoke(Action callback) => callback();

		public TResult Invoke<TResult>(Func<TResult> callback) => callback();

		public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default)
		{
			if (cancellationToken.IsCancellationRequested)
				return Task.FromCanceled(cancellationToken);

			callback();
			return Task.CompletedTask;
		}

		public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal) => _queued.Enqueue(callback);

		public IDisposable Schedule(TimeSpan delay, Action callback) => throw new NotSupportedException();

		public void RunQueued()
		{
			while (_queued.TryDequeue(out Action? callback))
				callback();
		}
	}
}
