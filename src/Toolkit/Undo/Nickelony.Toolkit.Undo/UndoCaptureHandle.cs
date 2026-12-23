namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The value a caller holds while a capture is open: <see cref="Commit"/> records the entry,
/// and disposal without it records nothing.
/// </summary>
/// <typeparam name="TState">The state that the change replaces.</typeparam>
/// <remarks>
/// The capture holds the places of its request until one of the two ends it, so a caller that never ends it keeps every
/// undo there refused.
/// </remarks>
public sealed class UndoCaptureHandle<TState> : IDisposable
{
	private readonly UndoHistory _history;
	private readonly UndoCaptureRequest<TState> _request;
	private readonly UndoOpenChange _open;
	private readonly TState _before;

	private int _isFinished;

	internal UndoCaptureHandle(UndoHistory history, UndoCaptureRequest<TState> request, UndoOpenChange open, TState before)
	{
		_history = history;
		_request = request;
		_open = open;
		_before = before;
	}

	/// <summary>Records one entry for the change that was made since the capture began.</summary>
	/// <returns>Whether a step holds the change now, or why none does.</returns>
	/// <exception cref="InvalidOperationException">The capture was committed or disposed already.</exception>
	/// <exception cref="ArgumentException">
	/// <see cref="UndoCaptureRequest{TState}.Group"/> belongs to another tracker and the state changed. Nothing is
	/// recorded, and the capture is finished.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The history takes the entry as <see cref="UndoHistory.Record"/> does, so a commit made while an undo or a redo
	/// runs in the same async flow records nothing. A change of others that was recorded in the same places since the
	/// capture began joins the step, because neither can be undone without the other.
	/// </para>
	/// <para>
	/// The state from before the capture leads nowhere when it does not hold what the document held there since: when such a
	/// change left the lists for good, as after a barrier, and when an undo or a redo of another flow changed the places
	/// after the capture had read them. The change then ends the history at its places as a barrier does, and
	/// <see cref="UndoHistory.BarrierDescription"/> says what came in between. A host asks who holds the places before the
	/// change, with <see cref="UndoHistory.TryBeginCapture"/>, and never gets there through its own changes.
	/// </para>
	/// <para>
	/// An exception of a function of the request ends the capture and comes to the caller. The history then ends at the places
	/// too, because the change was made and nothing can take it back.
	/// </para>
	/// </remarks>
	public UndoCaptureOutcome Commit()
	{
		if (Interlocked.Exchange(ref _isFinished, 1) != 0)
			throw new InvalidOperationException("The capture was committed or disposed already.");

		try
		{
			TState after = _request.CaptureState();
			IEqualityComparer<TState> comparer = _request.Comparer ?? EqualityComparer<TState>.Default;

			if (comparer.Equals(_before, after))
			{
				_history.Tracker.EndCapture(_open);
				return UndoCaptureOutcome.Unchanged;
			}

			bool isHeld = _history.Tracker.Record([_history], new UndoSwapEntry<TState>(_request, _before), _request.Group, _open);
			return isHeld ? UndoCaptureOutcome.Recorded : UndoCaptureOutcome.NoStep;
		}
		catch
		{
			_history.Tracker.EndCapture(_open, failure: "a change of it could not be recorded");
			throw;
		}
	}

	/// <summary>Ends the capture without recording an entry when <see cref="Commit"/> did not run.</summary>
	/// <remarks>
	/// The host puts the state from before the capture back first, and one that cannot, because others changed the places
	/// meanwhile, commits instead. When that state no longer leads anywhere, the history ends at the places, as it does at
	/// <see cref="Commit"/>.
	/// </remarks>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _isFinished, 1) == 0)
			_history.Tracker.EndCapture(_open);
	}
}
