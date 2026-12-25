namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers that an undo or a redo started from inside a run that holds the history is refused at once, and does not
/// wait for the lane of the run that waits for it.
/// </summary>
[TestClass]
public sealed class UndoReentryTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	// A call that waits for the run that made it never answers, so the test answers null for it instead of hanging.
	private static async Task<UndoResult?> AnswerOrNullAsync(ValueTask<UndoResult> call)
	{
		Task<UndoResult> task = call.AsTask();
		return await Task.WhenAny(task, Task.Delay(s_timeout)) == task ? await task : null;
	}

	// Each run holds its history and asks for the one of the other, so at most one of them may wait.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task TwoRunsWhoseEntriesUndoTheHistoryOfEachOther_BothEnd(bool isInAnotherTracker)
	{
		UndoTracker tracker = new();
		UndoHistory a = tracker.CreateHistory("a");
		UndoHistory b = (isInAnotherTracker ? new UndoTracker() : tracker).CreateHistory("b");
		using Barrier bothRun = new(participantCount: 2);
		UndoResult? inA = null;
		UndoResult? inB = null;

		a.Record(new RecordingUndoEntry("older"));
		b.Record(new RecordingUndoEntry("older"));

		a.Record(
			UndoEntryFactory.Create(
				"first",
				async cancellationToken =>
				{
					_ = bothRun.SignalAndWait(s_timeout, cancellationToken);
					inB = await b.UndoAsync(cancellationToken);
				},
				_ => ValueTask.CompletedTask
			)
		);

		b.Record(
			UndoEntryFactory.Create(
				"second",
				async cancellationToken =>
				{
					_ = bothRun.SignalAndWait(s_timeout, cancellationToken);
					inA = await a.UndoAsync(cancellationToken);
				},
				_ => ValueTask.CompletedTask
			)
		);

		UndoResult[] results = await Task
			.WhenAll(Task.Run(async () => await a.UndoAsync(Token), Token), Task.Run(async () => await b.UndoAsync(Token), Token))
			.WaitAsync(s_timeout, Token);

		Assert.IsTrue(results.All(result => result.Outcome == UndoOutcome.Applied));
		Assert.AreEqual(UndoOutcome.Refused, inA?.Outcome, "The history is older than the one that the run holds, so the call does not wait for it.");
		Assert.AreEqual(UndoOutcome.Applied, inB?.Outcome, "The other call waits for the run, which waits for nobody.");
	}

	/// <summary>
	/// A run that a handler starts is no part of the entry around it, so what its entry records in the first tracker is a
	/// change of its own there, as when nothing runs around it.
	/// </summary>
	[TestMethod]
	[DataRow(false, false)]
	[DataRow(true, false)]
	[DataRow(true, true)]
	public async Task ARecordOfAnEntryOfAnotherTracker_IsAStep_AlsoWhenAHandlerOfARunStartedTheUndo(bool isInHandler, bool isLeftBehind)
	{
		UndoTracker tracker = new();
		UndoHistory document = tracker.CreateHistory("document");
		UndoHistory notes = tracker.CreateHistory("notes");
		UndoHistory tool = new UndoTracker().CreateHistory("tool");
		UndoHistory helper = new UndoTracker().CreateHistory("helper");

		int value = 1;

		tool.Record(UndoEntryFactory.Create("tool", ChangeAndNote, () => { }));

		// The run of the helper ended before the flow that it left behind undoes in the tool.
		TaskCompletionSource isEnded = new();
		Task<UndoResult>? left = null;

		// The body in braces answers nothing, so the undo of the helper does not wait for the flow.
		helper.Record(UndoEntryFactory.Create("helper", () => { left = UndoAfterAsync(); }, () => { }));

		document.Record(new RecordingUndoEntry("edit"));
		document.MarkSaved();

		if (!isInHandler)
			_ = await tool.UndoAsync(Token);
		else
		{
			bool isStarted = false;

			document.Changed += (_, _) =>
			{
				if (isStarted)
					return;

				isStarted = true;
				Assert.IsTrue((isLeftBehind ? helper : tool).UndoAsync(Token).IsCompletedSuccessfully);
				isEnded.SetResult();
			};

			_ = await document.UndoAsync(Token);
		}

		if (left is not null)
			_ = await left;

		Assert.AreEqual(2, value);
		Assert.AreEqual("note", UndoTestHost.Show(notes.UndoSteps));
		Assert.IsTrue(notes.IsDirty);

		void ChangeAndNote()
		{
			value++;
			notes.Record(UndoEntryFactory.Create("note", () => value--, () => value++));
		}

		async Task<UndoResult> UndoAfterAsync()
		{
			await isEnded.Task;
			return await tool.UndoAsync(Token);
		}
	}

	[TestMethod]
	public async Task ACallThatComesBackThroughAnotherTracker_IsRefusedAtOnce()
	{
		UndoHistory level = new UndoTracker().CreateHistory("level");
		UndoHistory text = new UndoTracker().CreateHistory("text");
		UndoResult? nested = null;
		(IUndoEntry?, IUndoEntry?) running = default;

		IUndoEntry typing = UndoEntryFactory.Create(
			"typing",
			async cancellationToken =>
			{
				running = (level.Tracker.RunningEntry, text.Tracker.RunningEntry);
				nested = await AnswerOrNullAsync(level.UndoAsync(cancellationToken));
			},
			_ => ValueTask.CompletedTask
		);

		IUndoEntry rename = UndoEntryFactory.Create(
			"rename",
			async cancellationToken => _ = await text.UndoAsync(cancellationToken),
			_ => ValueTask.CompletedTask
		);

		text.Record(typing);
		level.Record(new RecordingUndoEntry("older"));
		level.Record(rename);

		Assert.AreEqual(UndoOutcome.Applied, (await level.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Refused, nested?.Outcome);
		Assert.AreEqual((rename, typing), running, "Each tracker knows the entry that runs in it.");
	}

	// The spanning undo holds the first history and waits for the second one, whose entry asks for the first.
	[TestMethod]
	public async Task AnEntryThatUndoesAnotherHistory_NextToASpanningUndoOfBoth_IsRefusedAndBothEnd()
	{
		UndoTracker tracker = new();
		UndoHistory tree = tracker.CreateHistory("tree");
		UndoHistory document = tracker.CreateHistory("document");
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		UndoResult? nested = null;

		tracker.RecordSpanning(new RecordingUndoEntry("rename"), [tree, document]);

		document.Record(
			UndoEntryFactory.Create(
				"paste",
				async cancellationToken =>
				{
					started.SetResult();
					await gate.Task;
					nested = await tree.UndoAsync(cancellationToken);
				},
				_ => ValueTask.CompletedTask
			)
		);

		Task<UndoResult> paste = document.UndoAsync(Token).AsTask();
		await started.Task;

		Task<UndoResult> rename = Task.Run(async () => await tree.UndoAsync(Token), Token);

		await Task.Delay(TestPolling.AbsenceWindow, Token);
		Assert.IsFalse(rename.IsCompleted, "The spanning undo waits for the document.");

		gate.SetResult();

		Assert.AreEqual(UndoOutcome.Applied, (await paste.WaitAsync(s_timeout, Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Refused, nested?.Outcome);
		Assert.AreEqual("rename", nested?.Description);
		Assert.AreEqual(UndoOutcome.Applied, (await rename.WaitAsync(s_timeout, Token)).Outcome);
	}

	// A history that nobody holds is free to a run inside a run, whatever the order.
	[TestMethod]
	public async Task AnEntryThatUndoesAFreeHistory_IsNotRefused()
	{
		UndoTracker tracker = new();
		UndoHistory tree = tracker.CreateHistory("tree");
		UndoHistory document = tracker.CreateHistory("document");
		UndoResult? nested = null;

		tree.Record(new RecordingUndoEntry("move"));

		document.Record(
			UndoEntryFactory.Create("paste", async cancellationToken => nested = await tree.UndoAsync(cancellationToken), _ => ValueTask.CompletedTask)
		);

		Assert.AreEqual(UndoOutcome.Applied, (await document.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, nested?.Outcome);
	}

	[TestMethod]
	[DataRow(false, false, "running", DisplayName = "an undo inside an undo")]
	[DataRow(true, true, "running", DisplayName = "a redo inside a redo")]
	[DataRow(false, true, null, DisplayName = "a redo inside an undo")]
	[DataRow(true, false, "older", DisplayName = "an undo inside a redo")]
	public async Task ACallOfTheSameHistoryFromInsideTheEntryOfARun_IsRefusedAtOnceAndTheRunEnds(
		bool outerIsRedo,
		bool nestedIsRedo,
		string? expectedDescription
	)
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		List<RunCompletedEventArgs> completed = [];
		UndoResult? nested = null;
		bool isArmed = false;

		tracker.RunCompleted += (_, args) => completed.Add(args);

		async ValueTask NestAsync(CancellationToken cancellationToken)
		{
			if (isArmed)
				nested = await AnswerOrNullAsync(nestedIsRedo ? history.RedoAsync(cancellationToken) : history.UndoAsync(cancellationToken));
		}

		history.Record(new RecordingUndoEntry("older"));
		history.Record(UndoEntryFactory.Create("running", NestAsync, NestAsync));

		if (outerIsRedo)
			Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(Token)).Outcome);

		completed.Clear();
		isArmed = true;

		UndoResult outer = await (outerIsRedo ? history.RedoAsync(Token) : history.UndoAsync(Token));

		Assert.IsNotNull(nested, "The nested call waited for the lane of the run that made it.");
		Assert.AreEqual(UndoOutcome.Refused, nested.Outcome);
		Assert.AreEqual(expectedDescription, nested.Description);
		Assert.Contains("inside a run", nested.Message ?? string.Empty);

		Assert.AreEqual(UndoOutcome.Applied, outer.Outcome, outer.Message);

		if (outerIsRedo)
		{
			Assert.AreSequenceEqual(["running", "older"], [.. history.UndoSteps.Select(step => step.Description)]);
			Assert.IsFalse(history.CanRedo);
		}
		else
		{
			Assert.AreSequenceEqual(["older"], [.. history.UndoSteps.Select(step => step.Description)]);
			Assert.AreSequenceEqual(["running"], [.. history.RedoSteps.Select(step => step.Description)]);
		}

		Assert.AreSequenceEqual(
			[(UndoOutcome.Refused, nestedIsRedo), (UndoOutcome.Applied, outerIsRedo)],
			[.. completed.Select(args => (args.Result.Outcome, args.IsRedo))]
		);

		isArmed = false;

		UndoResult next = await (outerIsRedo ? history.UndoAsync(Token) : history.RedoAsync(Token)).AsTask().WaitAsync(s_timeout, Token);

		Assert.AreEqual(UndoOutcome.Applied, next.Outcome, "The refusal left the lane free for the next run.");
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_FromInsideTheEntryOfARunOnTheHistory_IsRefusedAtOnce()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		UndoResult? nested = null;

		history.Record(new RecordingUndoEntry("older"));

		history.Record(
			UndoEntryFactory.Create(
				"running",

				async cancellationToken =>
				{
					nested = await AnswerOrNullAsync(history.UndoHereOnlyAsync(history.UndoSteps[0], cancellationToken));
				},

				_ => ValueTask.CompletedTask
			)
		);

		UndoResult outer = await history.UndoAsync(Token);

		Assert.IsNotNull(nested, "The nested call waited for the lane of the run that made it.");
		Assert.AreEqual(UndoOutcome.Refused, nested.Outcome);
		Assert.AreEqual(UndoOutcome.Applied, outer.Outcome, outer.Message);
		Assert.AreSequenceEqual(["older"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task ACallOfAnotherHistoryOfASpanningEntry_IsRefusedAtOnceBecauseTheRunHoldsEveryHistoryOfTheEntry()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		UndoResult? nested = null;

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(
				UndoEntryFactory.Create(
					"change a",

					async cancellationToken =>
					{
						nested = await AnswerOrNullAsync(b.UndoAsync(cancellationToken));
					},

					_ => ValueTask.CompletedTask
				)
			);

			b.Record(new RecordingUndoEntry("change b"));
		}

		UndoResult outer = await a.UndoAsync(Token);

		Assert.IsNotNull(nested, "The nested call waited for the lane that the spanning run holds.");
		Assert.AreEqual(UndoOutcome.Refused, nested.Outcome);
		Assert.AreEqual("Rename symbol", nested.Description);

		Assert.AreEqual(UndoOutcome.Applied, outer.Outcome, outer.Message);
		Assert.IsFalse(a.CanUndo || b.CanUndo);
		Assert.AreEqual("Rename symbol", b.NextRedo?.Description);
	}

	[TestMethod]
	public async Task ACallOfTheFirstHistoryFromInsideARunThatTheFirstRunStarted_IsRefusedToo()
	{
		UndoTracker tracker = new();

		UndoHistory first = tracker.CreateHistory("first");
		UndoHistory second = tracker.CreateHistory("second");

		UndoResult? nested = null;

		first.Record(new RecordingUndoEntry("older"));

		first.Record(
			UndoEntryFactory.Create(
				"first step",

				async cancellationToken =>
				{
					_ = await second.UndoAsync(cancellationToken);
				},

				_ => ValueTask.CompletedTask
			)
		);

		second.Record(
			UndoEntryFactory.Create(
				"second step",

				async cancellationToken =>
				{
					nested = await AnswerOrNullAsync(first.UndoAsync(cancellationToken));
				},

				_ => ValueTask.CompletedTask
			)
		);

		UndoResult outer = await first.UndoAsync(Token);

		Assert.IsNotNull(nested, "The nested call waited for the lane of the first run, which waits for the second run.");
		Assert.AreEqual(UndoOutcome.Refused, nested.Outcome);
		Assert.StartsWith("An undo or a redo cannot start from inside a run", nested.Message);

		Assert.AreEqual(UndoOutcome.Applied, outer.Outcome, outer.Message);
		Assert.AreSequenceEqual(["older"], [.. first.UndoSteps.Select(step => step.Description)]);
		Assert.IsFalse(second.CanUndo);
	}

	[TestMethod]
	public async Task ACallOfAFlowThatAnEndedInnerRunLeftBehind_IsRefusedWhileTheRunThatStartedTheInnerRunLasts()
	{
		UndoTracker tracker = new();

		UndoHistory first = tracker.CreateHistory("first");
		UndoHistory second = tracker.CreateHistory("second");

		TaskCompletionSource innerRunEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<UndoResult>? leftBehind = null;
		UndoResult? fromLeftBehind = null;

		second.Record(
			UndoEntryFactory.Create(
				"second step",

				cancellationToken =>
				{
					// The task carries the marker of the inner run, which has ended when the task calls the first history.
					leftBehind = Task.Run(
						async () =>
						{
							await innerRunEnded.Task.WaitAsync(s_timeout, cancellationToken);
							return await first.UndoAsync(cancellationToken);
						},

						cancellationToken
					);

					return ValueTask.CompletedTask;
				},

				_ => ValueTask.CompletedTask
			)
		);

		first.Record(
			UndoEntryFactory.Create(
				"first step",

				async cancellationToken =>
				{
					_ = await second.UndoAsync(cancellationToken);

					innerRunEnded.SetResult();

					if (leftBehind is not null)
						fromLeftBehind = await AnswerOrNullAsync(new ValueTask<UndoResult>(leftBehind));
				},

				_ => ValueTask.CompletedTask
			)
		);

		UndoResult outer = await first.UndoAsync(Token);

		Assert.IsNotNull(fromLeftBehind, "The call of the flow waited for the lane of the first run, which waits for it.");
		Assert.AreEqual(UndoOutcome.Refused, fromLeftBehind.Outcome);

		Assert.AreEqual(UndoOutcome.Applied, outer.Outcome, outer.Message);
		Assert.IsFalse(first.CanUndo || second.CanUndo);
	}

	[TestMethod]
	[DataRow("undo", false, DisplayName = "an undo whose newest entry spans a held history")]
	[DataRow("undo here only", false, DisplayName = "an undo here only whose newest entry spans a held history")]
	[DataRow("redo", false, DisplayName = "a redo whose newest entry spans a held history")]
	[DataRow("undo", true, DisplayName = "the same undo with a canceled token")]
	[DataRow("undo here only", true, DisplayName = "the same undo here only with a canceled token")]
	[DataRow("redo", true, DisplayName = "the same redo with a canceled token")]
	public async Task ACallOfAFreeHistoryWhoseNextEntrySpansAHeldHistory_IsRefusedAtOnce(string call, bool isCanceled)
	{
		UndoTracker tracker = new();

		UndoHistory first = tracker.CreateHistory("first");
		UndoHistory second = tracker.CreateHistory("second");

		UndoResult? nested = null;

		IUndoEntry running = UndoEntryFactory.Create(
			"running",

			async cancellationToken =>
			{
				CancellationToken token = isCanceled ? new CancellationToken(canceled: true) : cancellationToken;

				nested = await AnswerOrNullAsync(
					call switch
					{
						"undo" => second.UndoAsync(token),
						"undo here only" => second.UndoHereOnlyAsync(second.UndoSteps[0], token),
						_ => second.RedoAsync(token),
					}
				);
			},

			_ => ValueTask.CompletedTask
		);

		// The redo case needs the spanning step undone, and an entry of the first history below it for the run to move.
		if (call == "redo")
			first.Record(running);

		using (tracker.BeginGroup("Spanning step"))
		{
			first.Record(new RecordingUndoEntry("part of the first"));
			second.Record(new RecordingUndoEntry("part of the second"));
		}

		if (call == "redo")
			Assert.AreEqual(UndoOutcome.Applied, (await second.UndoAsync(Token)).Outcome);
		else
			first.Record(running);

		UndoResult outer = await first.UndoAsync(Token);

		Assert.IsNotNull(nested, "The nested call waited for the lane that the run holds, which the spanning entry covers.");
		Assert.AreEqual(UndoOutcome.Refused, nested.Outcome);
		Assert.AreEqual("Spanning step", nested.Description);

		Assert.AreEqual(UndoOutcome.Applied, outer.Outcome, outer.Message);

		string? stillThere = call == "redo" ? second.NextRedo?.Description : second.NextUndo?.Description;

		Assert.AreEqual("Spanning step", stillThere, "The refusal left the spanning step as it was.");
	}

	[TestMethod]
	public async Task AnUndoOfAnotherHistoryFromInsideARun_IsNotRefusedBecauseTheRunDoesNotHoldIt()
	{
		UndoTracker tracker = new();

		UndoHistory document = tracker.CreateHistory("document");
		UndoHistory explorer = tracker.CreateHistory("explorer");

		UndoResult? nested = null;

		explorer.Record(new RecordingUndoEntry("move"));

		document.Record(
			UndoEntryFactory.Create(
				"typing",

				async cancellationToken =>
				{
					nested = await AnswerOrNullAsync(explorer.UndoAsync(cancellationToken));
				},

				_ => ValueTask.CompletedTask
			)
		);

		UndoResult outer = await document.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Applied, outer.Outcome, outer.Message);
		Assert.IsNotNull(nested);
		Assert.AreEqual(UndoOutcome.Applied, nested.Outcome, nested.Message);
		Assert.IsFalse(explorer.CanUndo);
	}

	// The history is newer than the one that the run holds, so the run of the other flow cannot wait for this one.
	[TestMethod]
	public async Task AnUndoFromInsideARun_WaitsForANewerHistoryThatAnotherFlowUses()
	{
		UndoTracker tracker = new();

		UndoHistory document = tracker.CreateHistory("document");
		UndoHistory explorer = tracker.CreateHistory("explorer");

		TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		GatedUndoEntry rename = new("rename");
		UndoResult? nested = null;

		explorer.Record(new RecordingUndoEntry("move"));
		explorer.Record(rename);

		document.Record(
			UndoEntryFactory.Create(
				"typing",

				async cancellationToken =>
				{
					ValueTask<UndoResult> call = explorer.UndoAsync(cancellationToken);
					asked.SetResult();
					nested = await AnswerOrNullAsync(call);
				},

				_ => ValueTask.CompletedTask
			)
		);

		ValueTask<UndoResult> other = explorer.UndoAsync(Token);
		await rename.UndoStarted;

		ValueTask<UndoResult> outer = document.UndoAsync(Token);
		await asked.Task;
		rename.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await other).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await outer).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, nested?.Outcome, nested?.Message);
		Assert.AreEqual("move", nested?.Description);
	}

	[TestMethod]
	public async Task AHandlerOfChangedOfAnotherHistory_ThatBlocksOnAnUndoOfTheRunningHistory_IsRefusedAtOnce()
	{
		UndoTracker tracker = new();

		UndoHistory document = tracker.CreateHistory("document");
		UndoHistory other = tracker.CreateHistory("other");

		UndoResult? fromHandler = null;

		other.Record(new RecordingUndoEntry("other step"));
		document.Record(new RecordingUndoEntry("older"));
		document.Record(UndoEntryFactory.Create("running", other.Clear, () => { }));

		other.Changed += (_, _) =>
		{
			Task<UndoResult> nested = document.UndoAsync(Token).AsTask();

			if (nested.Wait(s_timeout, Token))
				fromHandler = nested.Result;
		};

		UndoResult outer = await document.UndoAsync(Token);

		Assert.IsNotNull(fromHandler, "The handler that the run raised waited for the lane of the run.");
		Assert.AreEqual(UndoOutcome.Refused, fromHandler.Outcome);

		Assert.AreEqual(UndoOutcome.Applied, outer.Outcome, outer.Message);
		Assert.AreSequenceEqual(["older"], [.. document.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task AHandlerOfChangedOfTheHistory_ThatBlocksOnAnUndo_RunsItAfterTheRunThatRaisedTheEvent()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		UndoResult? fromHandler = null;
		int armed = 0;

		history.Record(new RecordingUndoEntry("older"));
		history.Record(new RecordingUndoEntry("newer"));

		history.Changed += (_, _) =>
		{
			if (Interlocked.Exchange(ref armed, 0) == 0)
				return;

			Task<UndoResult> nested = history.UndoAsync(Token).AsTask();

			if (nested.Wait(s_timeout, Token))
				fromHandler = nested.Result;
		};

		armed = 1;

		UndoResult outer = await history.UndoAsync(Token).AsTask().WaitAsync(s_timeout, Token);

		Assert.AreEqual(UndoOutcome.Applied, outer.Outcome, outer.Message);

		Assert.IsNotNull(fromHandler, "The handler waited for a run that had ended.");
		Assert.AreEqual(UndoOutcome.Applied, fromHandler.Outcome, "The event follows the run, so the undo of the handler is a run of its own.");
		Assert.AreEqual("older", fromHandler.Description);

		Assert.IsFalse(history.CanUndo);
		Assert.AreSequenceEqual(["older", "newer"], [.. history.RedoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task AFlowThatOutlivesTheRun_MayUndoAgain()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		ExecutionContext? captured = null;

		history.Record(new RecordingUndoEntry("older"));
		history.Record(UndoEntryFactory.Create("running", () => captured = ExecutionContext.Capture(), () => { }));

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(Token)).Outcome);
		Assert.IsNotNull(captured);

		Task<UndoResult>? later = null;

		ExecutionContext.Run(captured, _ => later = history.UndoAsync(Token).AsTask(), state: null);

		Assert.IsNotNull(later);

		UndoResult result = await later.WaitAsync(s_timeout, Token);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, "The run ended, so the flow that it started no longer belongs to it.");
		Assert.AreEqual("older", result.Description);
	}

	[TestMethod]
	public async Task AnUndoStartedWithoutTheExecutionContext_QueuesBehindTheRunInsteadOfBeingRefused()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		TaskCompletionSource<bool> asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<UndoResult>? later = null;

		history.Record(new RecordingUndoEntry("older"));

		history.Record(
			UndoEntryFactory.Create(
				"running",

				async cancellationToken =>
				{
					// The answer of a call is decided before the call returns, so the entry reads it once the task has asked.
					using (ExecutionContext.SuppressFlow())
					{
						later = Task.Run(
							async () =>
							{
								ValueTask<UndoResult> call = history.UndoAsync(cancellationToken);

								asked.SetResult(call.IsCompleted);
								return await call;
							},

							cancellationToken
						);
					}

					_ = await asked.Task.WaitAsync(s_timeout, cancellationToken);
				},

				_ => ValueTask.CompletedTask
			)
		);

		UndoResult outer = await history.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Applied, outer.Outcome, outer.Message);
		Assert.IsNotNull(later);
		Assert.IsFalse(await asked.Task, "The undo that the run did not carry waits for the lane of the run instead of answering at once.");

		UndoResult result = await later.WaitAsync(s_timeout, Token);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
		Assert.AreEqual("older", result.Description);
	}

	[TestMethod]
	public async Task ACallFromTheCheckOfTheRunningEntry_IsRefusedAtOnce()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		UndoResult? nested = null;

		history.Record(new RecordingUndoEntry("older"));

		history.Record(
			new CheckingEntry(
				"running",

				async () =>
				{
					nested = await AnswerOrNullAsync(history.UndoAsync(Token));
					return UndoReadiness.Ready;
				}
			)
		);

		UndoResult outer = await history.UndoAsync(Token);

		Assert.IsNotNull(nested, "The nested call waited for the lane of the run whose check made it.");
		Assert.AreEqual(UndoOutcome.Refused, nested.Outcome);
		Assert.AreEqual(UndoOutcome.Applied, outer.Outcome, outer.Message);
		Assert.AreSequenceEqual(["older"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	// A pump of a host need not carry the flow of its caller, as a call whose flow is suppressed shows.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ACallFromAnEntryOnADispatcherThread_IsRefusedAtOnceBecauseTheRunMarksThatThread(bool isFlowSuppressed)
	{
		using DedicatedThreadDispatcher dispatcher = new("undo reentry thread");

		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { Dispatcher = dispatcher });
		UndoOutcome? nestedOutcome = null;

		history.Record(new RecordingUndoEntry("older") { Dispatcher = dispatcher });

		history.Record(
			new RecordingUndoEntry("running")
			{
				Dispatcher = dispatcher,

				// The call decides at once, so a call that is queued is not complete when it returns.
				OnUndo = () =>
				{
					ValueTask<UndoResult> call = history.UndoAsync(Token);
					nestedOutcome = call.IsCompleted ? call.Result.Outcome : UndoOutcome.Unknown;
				},
			}
		);

		Task<UndoResult> run;

		if (isFlowSuppressed)
		{
			using (ExecutionContext.SuppressFlow())
				run = history.UndoAsync(Token).AsTask();
		}
		else
			run = history.UndoAsync(Token).AsTask();

		UndoResult outer = await run.WaitAsync(s_timeout, Token);

		Assert.AreEqual(UndoOutcome.Applied, outer.Outcome, outer.Message);
		Assert.AreEqual(UndoOutcome.Refused, nestedOutcome);
	}

	private sealed class CheckingEntry(string description, Func<ValueTask<UndoReadiness>> check) : IUndoEntry
	{
		public string Description { get; } = description;

		public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => check();

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
	}

	/// <summary>Asks for places in every way that an entry has, and answers what was not free.</summary>
	private static async Task<string> AskForAsync(UndoHistory history, UndoPlaces places, CancellationToken cancellationToken)
	{
		List<string> held = [];

		UndoCaptureRequest<int> request = new()
		{
			Description = "capture",
			Author = "ada",
			Places = places,
			CaptureState = () => 0,
			ApplyState = _ => { },
		};

		if (history.TryBeginGroup("try", places, out UndoGroup? group, out _, "ada"))
			group.Dispose();
		else
			held.Add("TryBeginGroup");

		if (history.TryBeginCapture(request, out UndoCaptureHandle<int>? capture, out _))
			capture.EndUnchanged();
		else
			held.Add("TryBeginCapture");

		if (history.TryBeginSave("save", out UndoSaveHandle? save, out _))
			save.Dispose();
		else
			held.Add("TryBeginSave");

		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(s_timeout);

		try
		{
			using UndoGroup waited = await history.BeginGroupAsync("wait", places, "ada", timeout.Token);
		}
		catch (OperationCanceledException)
		{
			held.Add("BeginGroupAsync");
		}

		return string.Join(", ", held);
	}

	// Whoever started the run waits for its entries, so an entry that waited for a place of theirs would wait forever.
	[TestMethod]
	[DataRow("undo", false, false)]
	[DataRow("undo", true, false)]
	[DataRow("undo", true, true)]
	[DataRow("redo", true, false)]
	[DataRow("redo", true, true)]
	[DataRow("revert", false, false)]
	[DataRow("revert", true, false)]
	[DataRow("revert", true, true)]
	public async Task ThePlacesOfARun_AndThoseOfTheGroupsThatItsCallCameFrom_AreFreeToItsEntries(string call, bool isOnAnotherThread, bool isPlaceTaken)
	{
		using DedicatedThreadDispatcher dispatcher = new("undo reentry thread");

		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level", new UndoHistoryOptions { Dispatcher = isOnAnotherThread ? dispatcher : null });
		UndoPlaces room = UndoPlaces.Of("room");
		List<string> held = [];

		async ValueTask WorkAsync(CancellationToken cancellationToken)
		{
			UndoPlaces places = isPlaceTaken ? room : UndoPlaces.Of("room/floor");

			held.Add(await AskForAsync(history, places, cancellationToken));
			held.Add(await Task.Run(() => AskForAsync(history, places, cancellationToken), cancellationToken));
		}

		void Record() => history.Record(UndoEntryFactory.Create("floor", WorkAsync, WorkAsync, UndoPlaces.Of("room/floor"), "ada"));

		if (call != "revert")
			Record();

		if (call == "redo")
			_ = await history.UndoAsync(Token);

		held.Clear();

		// A group that took places can hold more of them than its changes.
		using UndoGroup group = isPlaceTaken ? await history.BeginGroupAsync("group", room, "ada", Token) : tracker.BeginGroup("group", "ada");

		if (call == "revert")
		{
			Record();

			using UndoGroup child = tracker.BeginGroup("child", "ada");
			Record();
		}

		// A pump of a host need not carry the flow of its caller, so the thread of the entry sees none of the groups.
		AsyncFlowControl? flow = isOnAnotherThread ? ExecutionContext.SuppressFlow() : null;

		Task<UndoResult> run = call switch
		{
			"undo" => history.UndoAsync(Token).AsTask(),
			"redo" => history.RedoAsync(Token).AsTask(),
			_ => group.RevertAsync(Token).AsTask(),
		};

		flow?.Undo();

		UndoResult result = await run;
		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
		Assert.IsTrue(held.TrueForAll(ways => ways.Length == 0), string.Join(" | ", held));
	}

	// The places are free to the entries of the run alone.
	[TestMethod]
	public async Task ThePlacesOfAGroupThatIsTakenBack_StayTakenForEveryoneElse_UntilTheRevertEnds()
	{
		UndoTestHost host = new();
		using UndoGroup group = await host.Level.BeginGroupAsync("group", UndoPlaces.Of("r1"), "ada", Token);
		bool? isFree = null;

		_ = host.Write(null, "r1/a", "1", onUndo: () => isFree = host.InOwnFlow(TryTake));

		Assert.AreEqual(UndoOutcome.Applied, (await group.RevertAsync(Token)).Outcome);
		Assert.IsFalse(isFree);
		Assert.IsTrue(host.InOwnFlow(TryTake));

		bool TryTake()
		{
			using UndoGroup? taken = host.Level.TryBeginGroup("other", UndoPlaces.Of("r1/b"), out UndoGroup? opened, out _, "ada") ? opened : null;
			return taken is not null;
		}
	}
}
