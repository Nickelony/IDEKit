namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The value a caller holds while a capture is open: <see cref="Commit"/> records the entry, <see cref="EndUnchanged"/>
/// says that there is none, and disposal without either records what the document holds by then.
/// </summary>
/// <typeparam name="TState">The state that the change replaces.</typeparam>
/// <remarks>
/// The capture holds the places of its request until one of the three ends it, so a caller that never ends it keeps every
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
	/// <exception cref="InvalidOperationException">The capture ended already.</exception>
	/// <exception cref="ArgumentException">
	/// <see cref="UndoCaptureRequest{TState}.Group"/> belongs to another tracker and there is an entry to record.
	/// Nothing is recorded, and the capture is finished.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The history takes the entry as <see cref="UndoHistory.Record"/> does, so a commit made while an undo or a redo
	/// runs in the same async flow records nothing. A change that was recorded in the same places since the capture began
	/// joins the step, because neither can be undone without the other.
	/// </para>
	/// <para>
	/// A state that equals the one before the change records nothing, and the history stays as it is. When another change was
	/// recorded in the places meanwhile, or another capture began there and is still open or ends at the same moment, equal
	/// states do not show that the host changed nothing: it can have put a value back that the other change is built on. The
	/// entry is recorded all the same then, and becomes one step with the other change. A host that changed nothing calls
	/// <see cref="EndUnchanged"/> instead.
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
			throw new InvalidOperationException("The capture ended already.");

		return Record();
	}

	/// <summary>
	/// Ends the capture of a host that changed nothing, such as an editor that lost the focus without an input.
	/// </summary>
	/// <exception cref="InvalidOperationException">The capture ended already.</exception>
	/// <remarks>
	/// Nothing is recorded and no history loses a step, whatever others did in the places meanwhile. It reads no state and
	/// takes the word of the host, so a host that changed something and put it back calls <see cref="Commit"/>.
	/// </remarks>
	public void EndUnchanged()
	{
		if (Interlocked.Exchange(ref _isFinished, 1) != 0)
			throw new InvalidOperationException("The capture ended already.");

		_history.Tracker.EndUnchanged(_open);
	}

	/// <summary>
	/// Ends the capture as <see cref="Commit"/> does when neither that call nor <see cref="EndUnchanged"/> ended it.
	/// </summary>
	/// <remarks>
	/// <para>
	/// So a change that threw halfway is a step that can be undone, and one that the host put back before the disposal
	/// records nothing. The two states tell which it is, so a state without an equality of its own needs a
	/// <see cref="UndoCaptureRequest{TState}.Comparer"/>, or a change that was put back leaves a step that changes
	/// nothing.
	/// </para>
	/// <para>
	/// An exception of a function of the request ends the history at the places, as for <see cref="Commit"/>. It goes
	/// to the <c>reportFault</c> of the tracker, because one that ended the change can be on its way to the caller.
	/// </para>
	/// </remarks>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _isFinished, 1) != 0)
			return;

		try
		{
			_ = Record();
		}
		catch (Exception exception)
		{
			_history.Tracker.Host.ReportFault(exception);
		}
	}

	private UndoCaptureOutcome Record()
	{
		try
		{
			_history.Tracker.BeginEnd(_open);

			TState after = _request.CaptureState();
			IEqualityComparer<TState> comparer = _request.Comparer ?? EqualityComparer<TState>.Default;

			if (comparer.Equals(_before, after) && _history.Tracker.TryEndEqual(_open))
				return UndoCaptureOutcome.Unchanged;

			bool isHeld = _history.Tracker.Record([_history], new UndoSwapEntry<TState>(_request, _before), _request.Group, _open);
			return isHeld ? UndoCaptureOutcome.Recorded : UndoCaptureOutcome.NoStep;
		}
		catch
		{
			_history.Tracker.EndFailed(_open, _request.Group);
			throw;
		}
	}
}
