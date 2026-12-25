using System.Collections.Concurrent;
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

	private async Task<UndoCommandResult?> RunUndoAsync(CommandRunner runner)
	{
		CommandRunResult ran = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);

		Assert.AreEqual(CommandRunOutcome.Completed, ran.Outcome, ran.Message);
		return ran.Value?.Deserialize<UndoCommandResult>(s_json);
	}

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
		Assert.AreEqual("Nothing to undo.", undoCommands.Commands[0].GetUnavailableReason());
		Assert.AreEqual("Nothing to redo.", undoCommands.Commands[1].GetUnavailableReason());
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
		Assert.AreEqual("Nothing to redo.", undoCommands.Commands[1].GetUnavailableReason());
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

		var caller = new AsyncLocal<string?>();

		using var undoCommands = new UndoCommandSet(tracker, new UndoCommandOptions { ResolveAuthor = () => caller.Value });
		CommandRunner runner = CreateRunner(undoCommands, [mute]);

		async Task<CommandRunResult> RunForAsync(string author, string commandId)
		{
			caller.Value = author;
			return await runner.RunAsync(new CommandRunRequest(commandId), TestContext.CancellationToken);
		}

		tracker.ActiveHistory = history;

		CommandRunResult ran = await RunForAsync("assistant", "audio.mute");

		Assert.AreEqual(CommandRunOutcome.Completed, ran.Outcome, ran.Message);
		Assert.AreSequenceEqual(["assistant"], history.NextUndo?.Authors ?? []);
		Assert.AreEqual("Nothing to undo.", undoCommands.Commands[0].GetUnavailableReason(), "The one without a name made no step.");

		CommandRunResult undone = await RunForAsync("assistant", UndoCommandSet.UndoCommandId);
		UndoCommandResult? answer = undone.Value?.Deserialize<UndoCommandResult>(s_json);

		Assert.AreEqual(UndoOutcome.Applied, answer?.Outcome);
		Assert.AreEqual("Mute", answer?.Description);
		Assert.AreSequenceEqual(["assistant"], answer?.Authors ?? []);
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
		Assert.AreEqual("floor", answer?.BlockingPlaces);
		Assert.IsFalse(answer?.IsBlockingInProgress);
		Assert.IsEmpty(log);
	}

	[TestMethod]
	public async Task AnUndoThatAChangeInProgressBlocks_SaysThatItIsStillGoingOn()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		using var undoCommands = new UndoCommandSet(tracker, new UndoCommandOptions { ResolveAuthor = () => "ada" });
		CommandRunner runner = CreateRunner(undoCommands);

		using (tracker.BeginGroup("Raise", "ada"))
			history.Record(Entry("raise", log, "floor"));

		tracker.ActiveHistory = history;

		UndoCaptureHandle<int> drag = history.BeginCapture(
			new UndoCaptureRequest<int>
			{
				Description = "Drag",
				Author = "grace",
				Places = UndoPlaces.Of("floor", "walls"),
				CaptureState = () => 0,
				ApplyState = _ => { },
			}
		);

		UndoCommandResult? refused = await RunUndoAsync(runner);

		Assert.AreEqual(UndoOutcome.Refused, refused?.Outcome);
		Assert.AreEqual("Drag", refused?.BlockingDescription);
		Assert.AreEqual("floor, walls", refused?.BlockingPlaces);
		Assert.IsTrue(refused?.IsBlockingInProgress);

		drag.Dispose();

		UndoCommandResult? applied = await RunUndoAsync(runner);

		Assert.AreEqual(UndoOutcome.Applied, applied?.Outcome, applied?.Message);
		Assert.IsNull(applied?.BlockingPlaces);
		Assert.IsFalse(applied?.IsBlockingInProgress);
	}

	[TestMethod]
	public async Task ARefusalThatNeverEnds_SaysThatTheSameCommandDoesNotHelp()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		tracker.ActiveHistory = history;

		using var undoCommands = new UndoCommandSet(tracker, new UndoCommandOptions { ResolveAuthor = () => "ada" });
		CommandRunner runner = CreateRunner(undoCommands);

		// The batch lies under the step of ada and over it, so the two become one step of both.
		using (UndoGroup batch = tracker.BeginGroup("Batch", "bob"))
		{
			history.Record(Entry("first", []));
			Task typing;

			using (ExecutionContext.SuppressFlow())
				typing = Task.Run(() => history.Record(UndoEntryFactory.Create("typing", () => { }, () => { }, author: "ada")), TestContext.CancellationToken);

			await typing;
			history.Record(Entry("last", []));
		}

		UndoCommandResult? refused = await RunUndoAsync(runner);

		Assert.AreEqual(UndoOutcome.Refused, refused?.Outcome);
		Assert.IsTrue(refused?.IsPermanent);
		Assert.EndsWith("only an undo or a redo for all authors runs it. The same command is refused again.", refused?.Message);
	}


	[TestMethod]
	public async Task ABlock_DisablesTheUndo_AndTheReasonNamesIt()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		using var undoCommands = new UndoCommandSet(tracker);
		CommandRunner runner = CreateRunner(undoCommands);

		history.Record(Entry("raise", log));
		tracker.ActiveHistory = history;

		int notifications = 0;
		runner.CommandStateChanged += (_, _) => notifications++;

		IDisposable block = history.BlockUndo("Edit trigger 7");

		Assert.AreEqual(2, notifications, "Each command tells its surfaces once.");
		Assert.AreEqual("'Edit trigger 7' is still going on.", runner.GetUnavailableReason(UndoCommandSet.UndoCommandId));

		UndoCommandResult? refused = await RunUndoAsync(runner);

		Assert.AreEqual(UndoOutcome.Refused, refused?.Outcome);
		Assert.AreEqual("Edit trigger 7", refused?.BlockingDescription);
		Assert.IsTrue(refused?.IsBlockingInProgress);

		block.Dispose();

		Assert.IsNull(runner.GetUnavailableReason(UndoCommandSet.UndoCommandId));
		Assert.AreEqual(UndoOutcome.Applied, (await RunUndoAsync(runner))?.Outcome);
	}

	[TestMethod]
	public void TheDescriptions_SayWhoseStepTheCommandsTake()
	{
		using var ofAll = new UndoCommandSet(new UndoTracker());
		using var ofOne = new UndoCommandSet(new UndoTracker(), new UndoCommandOptions { ResolveAuthor = () => "ada" });

		Assert.StartsWith("Undoes the newest step", ofAll.Commands[0].Description);
		Assert.StartsWith("Redoes the newest step", ofAll.Commands[1].Description);

		Assert.StartsWith("Undoes your newest step", ofOne.Commands[0].Description);
		Assert.StartsWith("Redoes your newest step", ofOne.Commands[1].Description);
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

	// A menu reads the title as it is told that it changed, and it stands for the person whoever changed the history.
	[TestMethod]
	[DataRow(null, null)]
	[DataRow(false, null)]
	[DataRow(true, null)]
	[DataRow(false, false)]
	[DataRow(true, true)]
	public async Task AStepOfAnotherAuthor_LeavesTheMenuOfThePersonWithTheStepOfThePerson(bool? setCarriesTheContext, bool? runnerCarriesTheContext)
	{
		using FakeThreadDispatcher? ofTheSet = CreateDispatcher(setCarriesTheContext);
		using FakeThreadDispatcher? ofTheRunner = CreateDispatcher(runnerCarriesTheContext);

		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		AsyncLocal<string?> caller = new() { Value = "person" };

		using var undoCommands = new UndoCommandSet(tracker, new UndoCommandOptions { Dispatcher = ofTheSet, ResolveAuthor = () => caller.Value });

		CommandRunner runner = new(
			new CommandCatalog([Command("walls.paint", "Paint"), .. undoCommands.Commands]),
			new CommandRunnerOptions { Dispatcher = ofTheRunner, BeginUndoGroup = undoCommands.BeginGroup }
		);

		ConcurrentQueue<string?> titles = [];

		undoCommands.Attach(runner);
		runner.CommandStateChanged += (_, _) => titles.Enqueue(undoCommands.Commands[0].GetContextTitle());
		tracker.ActiveHistory = history;

		using (undoCommands.BeginGroup(Command("walls.paint", "Paint")))
			history.Record(Entry("paint", [], "walls"));

		await SettleAsync();
		titles.Clear();

		async Task RunAssistantAsync()
		{
			caller.Value = "assistant";

			using (undoCommands.BeginGroup(Command("audio.mute", "Mute")))
			{
				history.Record(Entry("volume", [], "audio"));
				runner.RaiseCommandStateChanged();
				await Task.Yield();
			}

			Assert.AreEqual("Undo Mute", undoCommands.Commands[0].GetContextTitle());
			runner.RaiseCommandStateChanged();
		}

		await RunAssistantAsync();
		await SettleAsync();

		Assert.IsNotEmpty(titles);
		Assert.AreSequenceEqual(["Undo Paint"], [.. titles.Distinct()]);

		async Task SettleAsync()
		{
			foreach (FakeThreadDispatcher? dispatcher in (FakeThreadDispatcher?[])[ofTheSet, ofTheRunner])
				await (dispatcher?.InvokeAsync(() => { }, TestContext.CancellationToken) ?? Task.CompletedTask);
		}

		static FakeThreadDispatcher? CreateDispatcher(bool? carriesTheContext) =>
			carriesTheContext is { } carries ? new FakeThreadDispatcher { RunsInCallerContext = carries } : null;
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
	public async Task ThePreparationOfTheHost_RunsBeforeAnUndoAndARedo_AndTheNewestStepIsChosenAfterIt()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		history.Record(Entry("Mute", log));

		string? held = "Typing";

		using var undoCommands = new UndoCommandSet(
			tracker,

			new UndoCommandOptions
			{
				PrepareAsync = async (target, _) =>
				{
					await Task.Yield();
					log.Add("prepare");

					if (Interlocked.Exchange(ref held, null) is { } typed)
						target.Record(Entry(typed, log));
				},
			}
		);

		CommandRunner runner = CreateRunner(undoCommands);

		tracker.ActiveHistory = history;

		UndoCommandResult? undone = await RunUndoAsync(runner);

		_ = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.RedoCommandId), TestContext.CancellationToken);

		Assert.AreEqual("Typing", undone?.Description);
		Assert.AreSequenceEqual(["prepare", "undo Typing", "prepare", "redo Typing"], log);
	}

	// The surfaces dim the command, and a caller that runs it anyway, such as an agent, reads the answer that its description promises.
	[TestMethod]
	[DataRow("no active history", "edit.undo", "Nothing to undo.")]
	[DataRow("no active history", "edit.redo", "Nothing to redo.")]
	[DataRow("empty", "edit.undo", "Nothing to undo.")]
	[DataRow("empty", "edit.redo", "Nothing to redo.")]
	[DataRow("step of another author", "edit.undo", "Nothing to undo.")]
	public async Task ARunWithNothingToUndo_AnswersNothingToApply_WhileTheSurfacesDimTheCommand(string state, string id, string message)
	{
		UndoTracker tracker = new();

		if (state != "no active history")
			tracker.ActiveHistory = tracker.CreateHistory("level");

		if (state == "step of another author")
			tracker.ActiveHistory!.Record(Entry("Raise", []));

		using var undoCommands = new UndoCommandSet(tracker, new UndoCommandOptions { ResolveAuthor = state == "empty" ? null : () => "ada" });

		CommandRunner runner = CreateRunner(undoCommands);

		Assert.IsFalse(runner.CanRun(id));
		Assert.AreEqual(message, runner.GetUnavailableReason(id));

		CommandRunResult ran = await runner.RunAsync(new CommandRunRequest(id), TestContext.CancellationToken);

		Assert.AreEqual(CommandRunOutcome.Completed, ran.Outcome, ran.Message);

		UndoCommandResult? answer = ran.Value?.Deserialize<UndoCommandResult>(s_json);

		Assert.AreEqual(UndoOutcome.NothingToApply, answer?.Outcome);
		Assert.AreEqual(message, answer?.Message);
	}

	// An editor holds the first typing in a document back, so only the host knows of it until the preparation records it.
	[TestMethod]
	public async Task AChangeThatTheHostHoldsBack_IsOfferedAndUndone_AlsoWhenTheHistoryHasNoStep()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];
		string? held = "Typing";

		using var undoCommands = new UndoCommandSet(
			tracker,

			new UndoCommandOptions
			{
				PrepareAsync = (target, _) =>
				{
					if (Interlocked.Exchange(ref held, null) is { } typed)
						target.Record(Entry(typed, log));

					return ValueTask.CompletedTask;
				},

				HasPendingChanges = target => target == history && held is not null,
			}
		);

		CommandRunner runner = CreateRunner(undoCommands);

		Assert.IsFalse(runner.CanRun(UndoCommandSet.UndoCommandId), "No history is active.");

		tracker.ActiveHistory = history;

		Assert.IsTrue(runner.CanRun(UndoCommandSet.UndoCommandId));
		Assert.IsFalse(runner.CanRun(UndoCommandSet.RedoCommandId), "What is held back can be undone and not redone.");

		UndoCommandResult? undone = await RunUndoAsync(runner);

		Assert.AreEqual((UndoOutcome.Applied, "Typing"), (undone?.Outcome, undone?.Description));
		Assert.AreSequenceEqual(["undo Typing"], log);
		Assert.IsFalse(runner.CanRun(UndoCommandSet.UndoCommandId));
	}

	// What the preparation records becomes the newest step and ends the redo list, so neither title can name the step that is next now.
	[TestMethod]
	public async Task AChangeThatTheHostHoldsBack_TakesTheNameOffTheUndoAndTheRedoAway()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];
		string? held = null;

		using var undoCommands = new UndoCommandSet(
			tracker,

			new UndoCommandOptions
			{
				PrepareAsync = (target, _) =>
				{
					if (Interlocked.Exchange(ref held, null) is { } typed)
						target.Record(Entry(typed, log));

					return ValueTask.CompletedTask;
				},

				HasPendingChanges = _ => held is not null,
			}
		);

		CommandRunner runner = CreateRunner(undoCommands);

		history.Record(Entry("Rename symbol", log));
		history.Record(Entry("Sort lines", log));
		tracker.ActiveHistory = history;

		_ = await history.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(("Undo Rename symbol", "Redo Sort lines"), Titles(undoCommands));

		held = "Typing";

		Assert.AreEqual((null, null), Titles(undoCommands));
		Assert.IsTrue(runner.CanRun(UndoCommandSet.UndoCommandId));
		Assert.IsFalse(runner.CanRun(UndoCommandSet.RedoCommandId));

		UndoCommandResult? undone = await RunUndoAsync(runner);

		Assert.AreEqual((UndoOutcome.Applied, "Typing"), (undone?.Outcome, undone?.Description));
		Assert.AreEqual(("Undo Rename symbol", "Redo Typing"), Titles(undoCommands));
	}

	[TestMethod]
	public void RaiseCommandStateChanged_TellsTheSurfacesOnceForATurnOfTheDispatcher()
	{
		QueueingDispatcher dispatcher = new();
		using var undoCommands = new UndoCommandSet(new UndoTracker(), new UndoCommandOptions { Dispatcher = dispatcher });
		CommandRunner runner = CreateRunner(undoCommands);
		List<string?> raised = [];

		runner.CommandStateChanged += (_, e) => raised.Add(e.CommandId);

		undoCommands.RaiseCommandStateChanged();
		undoCommands.RaiseCommandStateChanged();
		dispatcher.RunQueued();

		Assert.AreSequenceEqual([UndoCommandSet.UndoCommandId, UndoCommandSet.RedoCommandId], raised);
	}

	[TestMethod]
	public async Task ThePreparationOfTheHost_KeepsTheAuthorOfTheCall()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];
		string author = "ada";

		using (tracker.BeginGroup("Raise", "ada"))
			history.Record(Entry("raise", log, "floor"));

		using (tracker.BeginGroup("Paint", "grace"))
			history.Record(Entry("paint", log, "walls"));

		using var undoCommands = new UndoCommandSet(
			tracker,

			new UndoCommandOptions
			{
				ResolveAuthor = () => author,

				PrepareAsync = (_, _) =>
				{
					author = "grace";
					return ValueTask.CompletedTask;
				},
			}
		);

		CommandRunner runner = CreateRunner(undoCommands);

		tracker.ActiveHistory = history;

		Assert.AreEqual("Undo Raise", undoCommands.Commands[0].GetContextTitle());

		UndoCommandResult? undone = await RunUndoAsync(runner);

		Assert.AreEqual("Raise", undone?.Description, "The command undoes the step that its title named.");
		Assert.AreSequenceEqual(["undo raise"], log);
	}

	// An entry of a history with no dispatcher runs where the command runs, which is the window thread of the host.
	[TestMethod]
	public async Task ThePreparationOfTheHost_ThatWaits_ComesBackToTheThreadOfTheCommand()
	{
		using DedicatedThreadDispatcher window = new();

		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		bool? isOnWindowThread = null;

		history.Record(UndoEntryFactory.Create("Raise", undo: () => isOnWindowThread = window.CheckAccess(), redo: () => { }));

		using var undoCommands = new UndoCommandSet(
			tracker,
			new UndoCommandOptions { PrepareAsync = async (_, cancellationToken) => await Task.Delay(TimeSpan.FromMilliseconds(1), cancellationToken) }
		);

		CommandRunner runner = new(
			new CommandCatalog([.. undoCommands.Commands]),
			new CommandRunnerOptions { Dispatcher = window, BeginUndoGroup = undoCommands.BeginGroup }
		);

		tracker.ActiveHistory = history;

		_ = await RunUndoAsync(runner);

		Assert.IsTrue(isOnWindowThread);
	}

	[TestMethod]
	public void ABlankNameOfTheAuthor_ThrowsWhereASurfaceReadsTheTitle()
	{
		UndoTracker tracker = new();
		tracker.ActiveHistory = tracker.CreateHistory("level");

		using var undoCommands = new UndoCommandSet(tracker, new UndoCommandOptions { ResolveAuthor = () => " " });

		_ = Assert.ThrowsExactly<ArgumentException>(() => undoCommands.Commands[0].GetContextTitle());
	}

	// The focus and a removal change the active history on two threads, and the set follows whatever is active in the end.
	[TestMethod]
	public void TheActiveHistoryThatTwoThreadsChange_IsTheOneThatTheCommandsFollow()
	{
		UndoTracker tracker = new();
		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory script = tracker.CreateHistory("script");

		using var undoCommands = new UndoCommandSet(tracker);
		CommandRunner runner = CreateRunner(undoCommands);
		List<int> strayRounds = [];
		int notificationCount = 0;

		runner.CommandStateChanged += (_, _) => notificationCount++;

		using Barrier start = new(participantCount: 2);
		using CancellationTokenSource end = new();

		// The set is busy at all times, so a thread waits for it between two of its steps and the other one can overtake it.
		Thread attaching = new(() =>
		{
			while (!end.IsCancellationRequested)
				undoCommands.Attach(runner);
		});

		attaching.Start();

		for (int round = 0; round < 1_000; round++)
		{
			tracker.ActiveHistory = null;

			Thread other = new(() => Activate(script));
			other.Start();
			Activate(level);
			other.Join();

			notificationCount = 0;
			tracker.ActiveHistory!.Record(UndoEntryFactory.Create("Raise", undo: () => { }, redo: () => { }));

			if (notificationCount == 0)
				strayRounds.Add(round);
		}

		end.Cancel();
		attaching.Join();

		Assert.IsEmpty(strayRounds, "The commands follow a history that is not active.");

		void Activate(UndoHistory history)
		{
			start.SignalAndWait();
			tracker.ActiveHistory = history;
		}
	}

	[TestMethod]
	public async Task APreparationThatThrowsOrIsCanceled_EndsTheRunWithNoStepUndone()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		history.Record(Entry("Mute", log));

		using var canceling = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
		bool cancels = false;

		using var undoCommands = new UndoCommandSet(
			tracker,

			new UndoCommandOptions
			{
				PrepareAsync = async (_, cancellationToken) =>
				{
					await Task.Yield();

					if (!cancels)
						throw new InvalidOperationException("The editor is gone.");

					await canceling.CancelAsync();
					cancellationToken.ThrowIfCancellationRequested();
				},
			}
		);

		CommandRunner runner = CreateRunner(undoCommands);

		tracker.ActiveHistory = history;

		CommandRunResult failed = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), TestContext.CancellationToken);

		Assert.AreEqual(CommandRunOutcome.Failed, failed.Outcome);
		Assert.Contains("The editor is gone.", failed.Message!);

		cancels = true;

		CommandRunResult canceled = await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId), canceling.Token);

		Assert.AreEqual(CommandRunOutcome.Canceled, canceled.Outcome);
		Assert.IsEmpty(log);
		Assert.IsTrue(history.CanUndo);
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

	// The history asks an older entry to merge on the thread of the record, and that entry can belong to the thread of the command.
	[TestMethod]
	public async Task AnUndoableCommand_WhoseHandlerEndsOnAnotherThread_RecordsOnTheThreadOfTheCommand()
	{
		using var main = new DedicatedThreadDispatcher("main");

		UndoHistory history = new UndoTracker().CreateHistory("level");
		bool? isOnMain = null;

		history.Changed += (_, _) => isOnMain = main.CheckAccess();

		CommandDescriptor mute = UndoableCommandFactory.Create<MuteArguments, string>(
			id: "audio.mute",
			kind: CommandKind.Action,
			history,

			handlerAsync: async (_, _, _) =>
			{
				await Task.Run(() => Thread.Sleep(20), TestContext.CancellationToken).ConfigureAwait(false);
				return new UndoableAnswer<string>("muted", Entry("Set volume", []));
			}
		);

		var runner = new CommandRunner(new CommandCatalog([mute]), new CommandRunnerOptions { Dispatcher = main });
		CommandRunResult ran = await runner.RunAsync(new CommandRunRequest("audio.mute"), TestContext.CancellationToken);

		Assert.AreEqual(CommandRunOutcome.Completed, ran.Outcome, ran.Message);
		Assert.IsTrue(isOnMain);
	}

	[TestMethod]
	public async Task ACommand_TakesBackWhatItDidThroughTheGroupOfItsRun_AndLeavesThatToTheBatchInsideOne()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		CommandDescriptor raise = CommandDescriptor.CreateWithoutResult(
			"rooms.raise-floors",
			CommandKind.Action,

			async (context, cancellationToken) =>
			{
				history.Record(Entry("Raise floor 1", log));

				if (tracker.CurrentGroup is { IsNested: false } group)
					_ = await group.RevertAsync(cancellationToken);

				throw new InvalidOperationException("Floor 2 cannot rise.");
			}
		);

		using var undoCommands = new UndoCommandSet(tracker);

		var runner = new CommandRunner(
			new CommandCatalog([raise]),
			new CommandRunnerOptions { BeginUndoGroup = undoCommands.BeginGroup, BeginBatchUndo = undoCommands.BeginBatch }
		);

		var request = new CommandRunRequest("rooms.raise-floors");

		Assert.AreEqual(CommandRunOutcome.Failed, (await runner.RunAsync(request, TestContext.CancellationToken)).Outcome);
		Assert.AreSequenceEqual(["undo Raise floor 1"], log);
		Assert.IsFalse(history.CanUndo);

		CommandBatchResult batch = await runner.RunBatchAsync(new CommandBatchRequest([request]), TestContext.CancellationToken);

		Assert.AreEqual((CommandRunOutcome.Failed, CommandBatchRevertOutcome.Reverted), (batch.Outcome, batch.Revert));
		Assert.AreSequenceEqual(["undo Raise floor 1", "undo Raise floor 1"], log);
		Assert.IsFalse(history.CanUndo);
	}

	private static (string? Undo, string? Redo) Titles(UndoCommandSet commands) =>
		(commands.Commands[0].GetContextTitle(), commands.Commands[1].GetContextTitle());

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
