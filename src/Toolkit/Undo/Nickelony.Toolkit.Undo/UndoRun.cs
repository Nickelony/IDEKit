namespace Nickelony.Toolkit.Undo;

/// <summary>
/// What one undo, redo or revert holds while it lasts: the lanes of the histories that it touches and the mark on its async
/// flow.
/// </summary>
/// <remarks>
/// <para>
/// The lanes are taken in the order of the creation sequence numbers, so two runs over the same histories cannot wait for
/// each other. From <see cref="BeginLocked"/> on, the histories count as running, so a record from outside waits until the
/// run ends.
/// </para>
/// <para>
/// A recorder in the marked flow knows that a change belongs to the running entry. The same mark tells a call that an entry,
/// a check or a handler makes from inside the run that the run, or a run that this run started inside of, holds the lane of
/// its history, or of a history that the step of the call spans, so the call is refused instead of waiting for a run that
/// waits for it.
/// </para>
/// </remarks>
internal sealed class UndoRun(UndoTracker tracker, UndoChangeSet changes)
{
	// What a call made from inside a run is told, because the call would wait for the lane of the run that waits for it.
	internal const string ReentryMessage =
		"An undo or a redo cannot start from inside a run that holds the history: it would wait for that run to end.";

	// The run whose flow started this one, which keeps its histories until this run ends. A flow that an inner run left behind carries the
	// marker of that run, so the run that started the inner one is the outer run while it lasts.
	private readonly UndoRun? _outer = tracker.RawRun?.FirstLiveRun();

	private readonly List<UndoHistory> _held = [];

	private UndoHistory[] _busy = [];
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
	internal bool WouldWaitForItself(IEnumerable<UndoHistory> histories) => _outer is { } outer && histories.Any(outer.Holds);

	/// <summary>Takes the lanes of histories, which are in the order of their creation.</summary>
	internal async ValueTask TakeLanesAsync(IReadOnlyList<UndoHistory> histories, CancellationToken cancellationToken)
	{
		foreach (UndoHistory history in histories)
		{
			await history.Lane.WaitAsync(cancellationToken).ConfigureAwait(true);
			_held.Add(history);
		}
	}

	/// <summary>Marks histories as running, which holds back the records that arrive from outside.</summary>
	internal void BeginLocked(IReadOnlyList<UndoHistory> histories)
	{
		_busy = [.. histories];

		foreach (UndoHistory busy in _busy)
			busy.RunCount++;
	}

	/// <summary>Goes on with one of the histories, and the others no longer count as running.</summary>
	internal void NarrowLocked(UndoHistory history)
	{
		foreach (UndoHistory other in _busy.Where(busy => busy != history))
			other.RunCount--;

		_busy = [history];
	}

	/// <summary>Ends the places of a step that failed in each of its histories, because it may have damaged them.</summary>
	internal void BarLocked(UndoNode node, string direction)
	{
		UndoTimeline timeline = tracker.Timeline;
		string description = $"the failed {direction} of \"{node.Description}\"";

		foreach (UndoStepList list in node.Lists)
			timeline.Bar(list, node.StepIn(list).Places, description, UndoDropKind.Failed, timeline.NextNumber(), changes);
	}

	/// <summary>Gives back the lanes of the histories that do not count as running.</summary>
	internal void ReleaseLanes()
	{
		foreach (UndoHistory history in _held.Except(_busy))
			_ = history.Lane.Release();

		_ = _held.RemoveAll(history => !_busy.Contains(history));
	}

	/// <summary>Ends the run, frees the histories, applies the records that waited and releases the lanes.</summary>
	/// <param name="node">The step that ran, or <see langword="null"/> when no step of a list did.</param>
	internal void End(UndoNode? node = null)
	{
		Volatile.Write(ref _isEnded, true);

		try
		{
			lock (tracker.Gate)
			{
				foreach (UndoHistory busy in _busy)
					busy.RunCount--;

				_busy = [];

				// What follows was not asked for by the call: other flows took the step along or recorded meanwhile.
				changes.RequestedBy = null;

				if (node is not null)
				{
					tracker.Timeline.EndRun(node);
					tracker.Timeline.Settle(node, changes);
				}

				tracker.Operations.Flush(changes);
			}
		}
		finally
		{
			ReleaseLanes();
		}
	}

	/// <summary>Whether this run, or a run that it started inside of, keeps a history busy.</summary>
	private bool Holds(UndoHistory candidate)
	{
		lock (tracker.Gate)
		{
			for (UndoRun? run = this; run is not null; run = run._outer)
			{
				if (run._busy.Contains(candidate))
					return true;
			}
		}

		return false;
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
