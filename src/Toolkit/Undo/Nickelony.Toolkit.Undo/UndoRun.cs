namespace Nickelony.Toolkit.Undo;

/// <summary>
/// What one undo, redo or revert holds while it lasts: the lanes of the histories that it touches and the mark on its async
/// flow.
/// </summary>
/// <remarks>
/// <para>
/// A lane lets one run at a time into a history. A run that starts inside no other one holds nothing while it waits, so
/// nobody waits for it. One that starts inside another one waits only for a history that was created after every history
/// that the runs around it hold, so no two runs can wait for each other. It takes any other one that is free, and refuses
/// the call for one that is busy.
/// </para>
/// <para>
/// A recorder in the marked flow knows that a change belongs to the running entry, unless a handler makes it. The same mark
/// tells a call that an entry, a check or a handler makes from inside the run that the run, or a run that this run started
/// inside of, holds the lane of its history, or of a history that the step of the call spans, so the call is refused instead
/// of waiting for a run that waits for it.
/// </para>
/// <para>
/// The trackers of a process share the mark and the order of their histories, because an entry of one tracker can undo in
/// another one. Each tracker guards its lanes with its own lock, and a run of another one is only read.
/// </para>
/// </remarks>
/// <param name="tracker">The tracker of the histories.</param>
/// <param name="caller">
/// What the call has open that started the run, with the group that the run takes back. Its places are free to the
/// entries too, because the flow stands still until the run ends.
/// </param>
internal sealed class UndoRun(UndoTracker tracker, UndoCallContext caller)
{
	// What a call made from inside a run is told, because the call would wait for the lane of the run that waits for it.
	internal const string ReentryMessage =
		"An undo or a redo cannot start from inside a run that holds the history: it would wait for that run to end.";

	internal const string BusyMessage =
		"Another undo or redo runs on the history, and a call from inside a run does not wait for it, because the two could wait for each other.";

	// The run whose flow started this one, and whether code of the host beside the entry of that run did.
	private readonly (UndoRun? Run, bool IsHostCall) _outer = FindOuter(OfFlow.Value);

	private UndoHistory[] _held = [];
	private IUndoEntry? _currentEntry;
	private IReadOnlyList<IUndoEntry> _entriesAhead = [];
	private bool _isEnded;

	/// <summary>
	/// The run that the calling flow stands in, whichever tracker it is of, or <see langword="null"/> for none. A flow that
	/// was started inside a run keeps the run after its end.
	/// </summary>
	internal static ReentryMark<UndoRunMark> OfFlow { get; } = new();

	/// <summary>
	/// The run whose flow started this one, which keeps its histories until this run ends, or <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// A flow that an inner run left behind carries the mark of that run, so the run that started the inner one is the outer
	/// run while it lasts.
	/// </remarks>
	internal UndoRun? Outer => _outer.Run;

	internal UndoCallContext Caller => caller;

	/// <summary>The entry that is checked or runs now, which for a group is one of its children.</summary>
	internal IUndoEntry? CurrentEntry => Volatile.Read(ref _currentEntry);

	/// <summary>The entries that will run before the one that is checked now, or none outside a check.</summary>
	internal IReadOnlyList<IUndoEntry> EntriesAhead
	{
		get => Volatile.Read(ref _entriesAhead);
		set => Volatile.Write(ref _entriesAhead, value);
	}

	/// <summary>Whether the run ended, after which a flow that inherited its marker no longer belongs to it.</summary>
	internal bool IsEnded => Volatile.Read(ref _isEnded);

	private UndoTracker Tracker => tracker;

	internal void Enter(IUndoEntry entry) => Volatile.Write(ref _currentEntry, entry);

	/// <summary>
	/// Notes that the calling flow runs code of the host beside the entry of its run, whose changes are its own.
	/// </summary>
	internal static void LeaveEntry()
	{
		if (OfFlow.Value is { IsHostCall: false } mark)
			OfFlow.Value = mark with { IsHostCall = true };
	}

	/// <summary>
	/// Whether the run started inside a run that holds one of the histories, so it would wait for the run that waits for it.
	/// </summary>
	internal bool WouldWaitForItself(IEnumerable<UndoHistory> histories) => OuterRuns().Any(outer => histories.Any(outer.Holds));

	/// <summary>
	/// Whether the run can wait for histories that others hold, because no run that holds one can wait for a run around this
	/// one.
	/// </summary>
	internal bool MayWaitFor(IEnumerable<UndoHistory> histories) => OuterRuns().All(outer => histories.All(outer.IsBefore));

	/// <summary>Waits until the run holds what a call asks for.</summary>
	/// <returns>Why the call may not wait, after which the run holds nothing; <see langword="null"/> once it holds them.</returns>
	/// <exception cref="OperationCanceledException">
	/// The token of the request was canceled before the run held them.
	/// </exception>
	internal async ValueTask<string?> TakeLanesAsync(UndoLaneRequest request)
	{
		lock (tracker.Gate)
			tracker.Lanes.Enter(request);

		return await tracker.AwaitAnswerAsync(request.Answered, request.CancellationToken).ConfigureAwait(true);
	}

	/// <summary>Takes histories that no run holds; the caller holds the lock of the tracker.</summary>
	internal void Hold(IReadOnlyList<UndoHistory> histories)
	{
		foreach (UndoHistory history in histories)
			history.Holder = this;

		Volatile.Write(ref _held, [.. histories]);
	}

	/// <summary>Gives back all histories but some of them, for which the calls that wait are asked again.</summary>
	internal void ReleaseLanes(IReadOnlyList<UndoStepList> except)
	{
		lock (tracker.Gate)
		{
			// A step asks before each of its entries, and one of thousands hardly ever has a history to give back.
			if (_held.Length != except.Count)
			{
				UndoHistory[] kept = [.. except.Select(list => list.History)];

				foreach (UndoHistory history in _held.Except(kept))
					history.Holder = null;

				Volatile.Write(ref _held, kept);
			}

			tracker.Lanes.Advance();
		}
	}

	/// <summary>Ends the run, whose flow then belongs to no run, and frees its histories.</summary>
	internal void End()
	{
		Volatile.Write(ref _isEnded, true);
		Volatile.Write(ref _currentEntry, null);

		ReleaseLanes(except: []);
	}

	/// <summary>
	/// Finds the first run of a tracker among this one and those whose entries started it, whether it ended or not.
	/// </summary>
	/// <remarks>
	/// A run that a handler started is no part of the entry around it, so what it changes in the tracker of that entry is a
	/// change of its own. Its flow still waits inside the outer run, which <see cref="Outer"/> names.
	/// </remarks>
	internal UndoRun? FindOf(UndoTracker owner)
	{
		UndoRun? run = this;

		while (run is not null && run.Tracker != owner)
			run = run._outer.IsHostCall ? null : run.Outer;

		return run;
	}

	/// <summary>Whether this run is another one, or an entry of that one started it.</summary>
	internal bool IsInside(UndoRun other) => this == other || OuterRuns().Contains(other);

	private bool Holds(UndoHistory history) => Volatile.Read(ref _held).Contains(history);

	private bool IsBefore(UndoHistory history) => Volatile.Read(ref _held).All(held => held.List.Sequence < history.List.Sequence);

	/// <summary>The runs that wait for this one, from the inner to the outer one.</summary>
	private IEnumerable<UndoRun> OuterRuns()
	{
		for (UndoRun? run = Outer; run is not null; run = run.Outer)
			yield return run;
	}

	/// <summary>
	/// Finds the run of a mark while it lasts, otherwise the first one around it that has not ended, and whether code of the
	/// host lies anywhere between that run and the call.
	/// </summary>
	private static (UndoRun? Run, bool IsHostCall) FindOuter(UndoRunMark? mark)
	{
		(UndoRun? Run, bool IsHostCall) outer = (mark?.Run, mark?.IsHostCall == true);

		while (outer.Run is { IsEnded: true } ended)
			outer = (ended.Outer, outer.IsHostCall || ended._outer.IsHostCall);

		return outer;
	}
}
