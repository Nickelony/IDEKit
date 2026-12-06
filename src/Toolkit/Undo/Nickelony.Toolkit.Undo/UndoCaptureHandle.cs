namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The value a caller holds while a capture is open: <see cref="Commit"/> records the entry,
/// and disposal without it records nothing.
/// </summary>
/// <typeparam name="TState">The state that the change replaces.</typeparam>
public sealed class UndoCaptureHandle<TState> : IDisposable
{
	private readonly UndoHistory _history;
	private readonly UndoCaptureRequest<TState> _request;
	private readonly TState _before;

	private int _isFinished;

	internal UndoCaptureHandle(UndoHistory history, UndoCaptureRequest<TState> request, TState before)
	{
		_history = history;
		_request = request;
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
	/// history whose <see cref="UndoHistoryOptions.MaxDepth"/> is zero.
	/// </remarks>
	public bool Commit()
	{
		if (Interlocked.Exchange(ref _isFinished, 1) != 0)
			throw new InvalidOperationException("The capture was committed or disposed already.");

		TState after = _request.CaptureState();
		IEqualityComparer<TState> comparer = _request.Comparer ?? EqualityComparer<TState>.Default;

		if (comparer.Equals(_before, after))
			return false;

		_history.Record(new UndoSwapEntry<TState>(_request, _before), _request.Group);
		return true;
	}

	/// <summary>Ends the capture without recording an entry when <see cref="Commit"/> did not run.</summary>
	public void Dispose() => Interlocked.Exchange(ref _isFinished, 1);
}
