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
/// A recorder in the marked flow knows that a change belongs to the running entry. The same mark tells a call that an entry,
/// a check or a handler makes from inside the run that the run, or a run that this run started inside of, holds the lane of
/// its history, or of a history that the step of the call spans, so the call is refused instead of waiting for a run that
/// waits for it.
/// </para>
/// <para>
/// The trackers of a process share the mark and the order of their histories, because an entry of one tracker can undo in
/// another one. Each tracker guards its lanes with its own lock, and a run of another one is only read.
/// </para>
/// </remarks>
internal sealed class UndoRun(UndoTracker tracker)
{
	// What a call made from inside a run is told, because the call would wait for the lane of the run that waits for it.
	internal const string ReentryMessage =
		"An undo or a redo cannot start from inside a run that holds the history: it would wait for that run to end.";

	internal const string BusyMessage =
		"Another undo or redo runs on the history, and a call from inside a run does not wait for it, because the two could wait for each other.";

	private static readonly ReentryMark<UndoRun> s_mark = new();

	private UndoHistory[] _held = [];
	private IUndoEntry? _currentEntry;
	private bool _isEnded;

	/// <summary>
	/// The run that the calling flow belongs to, whichever tracker it is of, or <see langword="null"/> for none. A flow that
	/// was started inside a run keeps the run after its end.
	/// </summary>
	internal static UndoRun? OfFlow
	{
		get => s_mark.Value;
		set => s_mark.Value = value;
	}

	/// <summary>
	/// The run whose flow started this one, which keeps its histories until this run ends, or <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// A flow that an inner run left behind carries the mark of that run, so the run that started the inner one is the outer
	/// run while it lasts.
	/// </remarks>
	internal UndoRun? Outer { get; } = OfFlow?.FirstLiveRun();

	/// <summary>The entry that is checked or runs now, which for a group is one of its children.</summary>
	internal IUndoEntry? CurrentEntry => Volatile.Read(ref _currentEntry);

	/// <summary>Whether the run ended, after which a flow that inherited its marker no longer belongs to it.</summary>
	internal bool IsEnded => Volatile.Read(ref _isEnded);

	private UndoTracker Tracker => tracker;

	internal void Enter(IUndoEntry entry) => Volatile.Write(ref _currentEntry, entry);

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
	/// <exception cref="OperationCanceledException">The token was canceled before the run held them.</exception>
	internal async ValueTask<string?> TakeLanesAsync(UndoLaneRequest request, CancellationToken cancellationToken)
	{
		// A call that can never go on is told so, whatever became of its token.
		if (WouldWaitForItself(request.First))
			return ReentryMessage;

		// A call that needs no history has nothing to wait for and answers as it is.
		if (request.First.Count > 0)
			cancellationToken.ThrowIfCancellationRequested();

		lock (tracker.Gate)
			tracker.Lanes.Enter(request);

		if (request.Answered.IsCompleted)
			return await request.Answered.ConfigureAwait(true);

		using (cancellationToken.UnsafeRegister(_ => StopWaiting(), state: null))
			return await UndoHostCalls.LeaveLockAsync(request.Answered).ConfigureAwait(true);

		void StopWaiting()
		{
			lock (tracker.Gate)
			{
				if (tracker.Lanes.Leave(request))
					request.Cancel(cancellationToken);
			}
		}
	}

	/// <summary>Takes histories that no run holds; the caller holds the lock of the tracker.</summary>
	internal void Hold(IReadOnlyList<UndoHistory> histories)
	{
		foreach (UndoHistory history in histories)
			history.Holder = this;

		Volatile.Write(ref _held, [.. histories]);
	}

	/// <summary>Gives back all histories but some, for which the calls that wait are asked again.</summary>
	internal void ReleaseLanes(IReadOnlyList<UndoHistory> except)
	{
		lock (tracker.Gate)
		{
			foreach (UndoHistory history in _held.Except(except))
				history.Holder = null;

			Volatile.Write(ref _held, [.. _held.Intersect(except)]);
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

	/// <summary>Finds the first run of a tracker among this one and those that started it, whether it ended or not.</summary>
	internal UndoRun? FindOf(UndoTracker owner)
	{
		UndoRun? run = this;

		while (run is not null && run.Tracker != owner)
			run = run.Outer;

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

	/// <summary>Returns this run while it lasts, otherwise the first run that started it and has not ended.</summary>
	private UndoRun? FirstLiveRun()
	{
		for (UndoRun? run = this; run is not null; run = run.Outer)
		{
			if (!run.IsEnded)
				return run;
		}

		return null;
	}
}
