using System.Collections.Concurrent;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers the flow that the code of the host is called in: a handler, a question to an older entry, a disposal and the reporter
/// of the faults see neither the author nor the group of the call that caused them, and they leave nothing in it.
/// </summary>
[TestClass]
public sealed class UndoHostContextTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	private readonly AsyncLocal<string?> _caller = new();
	private readonly ConcurrentQueue<string> _calls = [];
	private readonly UndoTracker _tracker;
	private readonly UndoHistory _level;

	public UndoHostContextTests()
	{
		_caller.Value = "person";

		_tracker = new UndoTracker(reportFault: _ => Note("reportFault"));
		_level = _tracker.CreateHistory("level", new UndoHistoryOptions { MaxDepth = 2 });
	}

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	[TestMethod]
	public async Task WhatTheHostIsCalledFor_SeesNeitherTheAuthorNorTheGroupOfTheFlowThatCausedIt()
	{
		// The thread keeps the flow that made it, so a call that brings no flow of its own runs in that one.
		_caller.Value = "window";
		using FakeThreadDispatcher other = new();
		_caller.Value = "person";

		using FakeThreadDispatcher carrying = new() { RunsInCallerContext = true };

		_tracker.ActiveHistoryChanged += (_, _) => Note("ActiveHistoryChanged");
		_tracker.RunCompleted += (_, _) => Note("RunCompleted");
		_level.Changed += (_, _) => Note("Changed");
		_level.StepChanged += (_, _) => Note("StepChanged");

		_caller.Value = "assistant";

		_level.Record(new TellingEntry(Note) { Text = "typing", IsMerging = true });
		_level.Record(new TellingEntry(Note) { Text = "typed on", IsMerging = true });
		_level.Record(new TellingEntry(Note) { Text = "faulty", FailsToDispose = true });
		_level.Record(new TellingEntry(Note) { Text = "other thread", Dispatcher = other });
		_level.Record(new TellingEntry(Note) { Text = "carrying thread", Dispatcher = carrying });

		_calls.Clear();

		// The group is open in the flow of each call below, and the call that fills it comes after the ones that others follow.
		using (_tracker.BeginGroup("batch"))
		{
			_tracker.ActiveHistory = _level;
			_level.Clear();
		}

		_level.Record(new TellingEntry(Note) { Text = "typing", IsMerging = true });
		_level.Record(new TellingEntry(Note) { Text = "typed on", IsMerging = true });
		_ = await _level.UndoAsync(Token);

		_level.Record(new TellingEntry(Note) { Text = "faulty", FailsToDispose = true });
		_level.Clear();

		await other.InvokeAsync(() => { }, Token);
		await carrying.InvokeAsync(() => { }, Token);

		string[] expected =
		[
			"ActiveHistoryChanged", "RunCompleted", "Changed", "StepChanged", "reportFault",
			"TryMerge typing", "Dispose typed on", "Dispose faulty", "Dispose other thread", "Dispose carrying thread",
		];

		Assert.IsEmpty(expected.Except(_calls.Select(call => call.Split(':')[0])).ToArray(), "The test reaches every call.");
		Assert.AreEqual(string.Empty, string.Join(", ", _calls.Where(call => !call.EndsWith(": person, no group", StringComparison.Ordinal)).Distinct()));
		Assert.AreEqual("assistant", _caller.Value);
	}

	[TestMethod]
	public async Task WhatAHandlerOpens_StaysOutOfTheFlowThatCausedTheEvent()
	{
		UndoHistory tree = _tracker.CreateHistory("tree");
		List<UndoGroup> opened = [];

		tree.Changed += (_, _) =>
		{
			_caller.Value = "handler";

			if (opened.Count == 0 && _level.TryBeginGroup("follow", UndoPlaces.Everything, out UndoGroup? group, out _, "handler"))
				opened.Add(group);
		};

		tree.Record(new RecordingUndoEntry("move"));

		Assert.HasCount(1, opened);
		Assert.AreEqual("person", _caller.Value);

		using (UndoGroup own = _tracker.BeginGroup("own"))
			Assert.IsFalse(own.IsNested, "The group of the handler reached the flow of the record.");

		opened[0].Dispose();
		_level.Record(new RecordingUndoEntry("typing"));

		Assert.AreEqual("typing", UndoTestHost.Show(_level.UndoSteps));
		Assert.AreEqual(UndoOutcome.Applied, (await _level.UndoAsync(Token)).Outcome);
	}

	// The wait would never end, because the run waits for the disposal.
	[TestMethod]
	public async Task ACallFromADisposalInsideARun_IsStillKnownAsOneOfTheRun()
	{
		UndoHistory tree = _tracker.CreateHistory("tree");
		UndoResult? answer = null;

		void Undo(string call)
		{
			Task<UndoResult> nested = _level.UndoAsync(Token).AsTask();

			if (nested.Wait(s_timeout, Token))
				answer = nested.Result;
		}

		tree.Record(new TellingEntry(Undo) { Text = "node" });
		_level.Record(new RecordingUndoEntry("older"));
		_level.Record(UndoEntryFactory.Create("newer", tree.Clear, () => { }));

		Assert.AreEqual(UndoOutcome.Applied, (await _level.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Refused, answer?.Outcome, "The disposal waited for the run that waits for it.");
	}

	[TestMethod]
	public async Task ACallFromADisposalOnAnotherThread_IsNoneOfTheRun_BecauseTheRunDoesNotWaitForIt()
	{
		using FakeThreadDispatcher carrying = new() { RunsInCallerContext = true };
		TaskCompletionSource<Task<UndoResult>> asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

		UndoHistory tree = _tracker.CreateHistory("tree");
		tree.Record(new TellingEntry(_ => asked.SetResult(_level.UndoAsync(Token).AsTask())) { Text = "node", Dispatcher = carrying });

		_level.Record(new RecordingUndoEntry("older"));
		_level.Record(UndoEntryFactory.Create("newer", ClearTree, _ => ValueTask.CompletedTask));

		Assert.AreEqual(UndoOutcome.Applied, (await _level.UndoAsync(Token)).Outcome);
		Assert.AreEqual("older", (await (await asked.Task).WaitAsync(s_timeout, Token)).Step?.Description);
		Assert.IsFalse(_level.CanUndo);

		async ValueTask ClearTree(CancellationToken cancellationToken)
		{
			tree.Clear();
			_ = await asked.Task.WaitAsync(s_timeout, Token);
		}
	}

	private void Note(string call)
	{
		using UndoGroup probe = _tracker.BeginGroup("probe");
		_calls.Enqueue($"{call}: {_caller.Value}, {(probe.IsNested ? "in a group" : "no group")}");
	}

	/// <summary>An entry that tells about the members that no caller of the history asked for.</summary>
	private sealed class TellingEntry(Action<string> note) : IUndoEntry, IDisposable
	{
		public required string Text { get; init; }

		public bool IsMerging { get; init; }

		public bool FailsToDispose { get; init; }

		public string Description => Text;

		public IUiDispatcher? Dispatcher { get; init; }

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public bool TryMerge(IUndoEntry newer)
		{
			note($"TryMerge {Text}");
			return IsMerging && newer is TellingEntry { IsMerging: true };
		}

		public void Dispose()
		{
			note($"Dispose {Text}");

			if (FailsToDispose)
				throw new InvalidOperationException("The file is in use.");
		}
	}
}
