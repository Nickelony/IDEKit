namespace Nickelony.Toolkit.Undo;

/// <summary>
/// What one undo, redo or revert holds while it lasts: the lanes of the histories that it touches and the mark on its async
/// flow.
/// </summary>
/// <remarks>
/// <para>
/// A lane lets one run at a time into a history. A run waits only for a lane whose history was created after every history
/// that it holds, or that a run around it holds, so no two runs can wait for each other. A run that starts inside another
/// one and cannot keep that order takes a lane that is free and never waits.
/// </para>
/// <para>
/// A recorder in the marked flow knows that a change belongs to the running entry. The same mark tells a call that an entry,
/// a check or a handler makes from inside the run that the run, or a run that this run started inside of, holds the lane of
/// its history, or of a history that the step of the call spans, so the call is refused instead of waiting for a run that
/// waits for it.
/// </para>
/// </remarks>
internal sealed class UndoRun(UndoTracker tracker)
{
	// What a call made from inside a run is told, because the call would wait for the lane of the run that waits for it.
	internal const string ReentryMessage =
		"An undo or a redo cannot start from inside a run that holds the history: it would wait for that run to end.";

	internal const string BusyMessage =
		"Another undo or redo runs on the history, and a call from inside a run does not wait for it, because the two could wait for each other.";

	// The run whose flow started this one, which keeps its histories until this run ends. A flow that an inner run left behind carries the
	// marker of that run, so the run that started the inner one is the outer run while it lasts.
	private readonly UndoRun? _outer = tracker.RawRun?.FirstLiveRun();

	private UndoHistory[] _held = [];
	private IUndoEntry? _currentEntry;
	private bool _isEnded;

	/// <summary>The entry that is checked or runs now, which for a group is one of its children.</summary>
	internal IUndoEntry? CurrentEntry => Volatile.Read(ref _currentEntry);

	/// <summary>Whether the run ended, after which a flow that inherited its marker no longer belongs to it.</summary>
	internal bool IsEnded => Volatile.Read(ref _isEnded);

	internal void Enter(IUndoEntry entry) => Volatile.Write(ref _currentEntry, entry);

	/// <summary>
	/// Whether the run started inside a run that holds one of the histories, so it would wait for the run that waits for it.
	/// </summary>
	internal bool WouldWaitForItself(IEnumerable<UndoHistory> histories) => OuterRuns().Any(outer => histories.Any(outer.Holds));

	/// <summary>Takes the lanes of histories, which are in the order of their creation.</summary>
	/// <returns>
	/// <see langword="true"/> when the run holds them; <see langword="false"/> when another run holds one of them and
	/// waiting for it could be a circle, after which this run holds none.
	/// </returns>
	internal async ValueTask<bool> TakeLanesAsync(IReadOnlyList<UndoHistory> histories, CancellationToken cancellationToken)
	{
		foreach (UndoHistory history in histories)
		{
			if (OuterRuns().All(outer => outer.IsBefore(history)))
				_ = await UndoHostCalls.LeaveLockAsync(history.Lane.WaitAsync(Timeout.Infinite, cancellationToken)).ConfigureAwait(true);
			else if (!history.Lane.Wait(millisecondsTimeout: 0, CancellationToken.None))
			{
				ReleaseLanes(except: []);
				return false;
			}

			Volatile.Write(ref _held, [.. _held, history]);
		}

		return true;
	}

	/// <summary>Gives back the lanes of all histories but some.</summary>
	internal void ReleaseLanes(IReadOnlyList<UndoHistory> except)
	{
		UndoHistory[] released = [.. _held.Except(except)];
		Volatile.Write(ref _held, [.. _held.Intersect(except)]);

		foreach (UndoHistory history in released)
			_ = history.Lane.Release();
	}

	/// <summary>Ends the run, whose flow then belongs to no run, and frees its histories.</summary>
	internal void End()
	{
		Volatile.Write(ref _isEnded, true);
		Volatile.Write(ref _currentEntry, null);

		ReleaseLanes(except: []);
	}

	/// <summary>Whether this run is another one, or an entry of that one started it.</summary>
	internal bool IsInside(UndoRun other) => this == other || OuterRuns().Contains(other);

	private bool Holds(UndoHistory history) => Volatile.Read(ref _held).Contains(history);

	private bool IsBefore(UndoHistory history) => Volatile.Read(ref _held).All(held => held.List.Sequence < history.List.Sequence);

	/// <summary>The runs that wait for this one, from the inner to the outer one.</summary>
	private IEnumerable<UndoRun> OuterRuns()
	{
		for (UndoRun? run = _outer; run is not null; run = run._outer)
			yield return run;
	}

	/// <summary>Returns this run while it lasts, otherwise the first run that started it and has not ended.</summary>
	private UndoRun? FirstLiveRun()
	{
		for (UndoRun? run = this; run is not null; run = run._outer)
		{
			if (!run.IsEnded)
				return run;
		}

		return null;
	}
}
