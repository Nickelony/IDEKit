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
	/// <returns>
	/// <see langword="true"/> when the state changed and the history received the entry; otherwise,
	/// <see langword="false"/>.
	/// </returns>
	/// <exception cref="InvalidOperationException">The capture was committed or disposed already.</exception>
	/// <exception cref="ArgumentException">
	/// <see cref="UndoCaptureRequest{TState}.Group"/> belongs to another tracker and the state changed. Nothing is
	/// recorded, and the capture is finished.
	/// </exception>
	/// <remarks>
	/// The history takes the entry as <see cref="UndoHistory.Record"/> does, so a commit made while an undo or a redo
	/// runs in the same async flow returns <see langword="true"/> and records nothing, and so does a commit to a
	/// history whose <see cref="UndoHistoryOptions.MaxDepth"/> is zero. A change of others that was recorded in the same
	/// places since the capture began joins the step, because neither can be undone without the other. When such a change
	/// left the lists for good, as after a barrier, the capture leaves no step.
	/// </remarks>
	public bool Commit()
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
				return false;
			}

			_history.Tracker.Record([_history], new UndoSwapEntry<TState>(_request, _before), _request.Group, _open);
			return true;
		}
		catch
		{
			_history.Tracker.EndCapture(_open);
			throw;
		}
	}

	/// <summary>Ends the capture without recording an entry when <see cref="Commit"/> did not run.</summary>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _isFinished, 1) == 0)
			_history.Tracker.EndCapture(_open);
	}
}
