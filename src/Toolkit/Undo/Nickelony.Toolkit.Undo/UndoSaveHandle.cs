namespace Nickelony.Toolkit.Undo;

/// <summary>
/// A save of a document that is on its way to the file. It counts as failed unless <see cref="Complete"/> is called, so no
/// exception of the host leaves a history that reports no unsaved changes for a file that was not written.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="UndoHistory.TryBeginSave"/> begins it. The host reads the document, calls <see cref="EndReading"/>, writes
/// the file and calls <see cref="Complete"/>. <see cref="UndoHistory.IsDirty"/> is <see langword="true"/> until the save
/// ended, because the file holds nothing for sure while it is written.
/// </para>
/// <para>
/// The saved point is the state at <see cref="EndReading"/>, so what others change while the file is written is unsaved.
/// The save has no point when a change reached the history while the document was read, because the host can have read a
/// half of it. The history then stays dirty until the next save.
/// </para>
/// </remarks>
public sealed class UndoSaveHandle : IDisposable
{
	private readonly UndoTracker _tracker;
	private readonly UndoSaveState _pending;

	internal UndoSaveHandle(UndoTracker tracker, UndoSaveState pending)
	{
		_tracker = tracker;
		_pending = pending;
	}

	/// <summary>Says that the document is read, after which others can change it again.</summary>
	/// <remarks>
	/// Without this call, the save holds the whole history until it ends, which is right for a host that writes while it reads.
	/// </remarks>
	public void EndReading() => _tracker.Change(changes => _tracker.Timeline.EndReading(_pending, changes));

	/// <summary>Says that the file holds what was read.</summary>
	public void Complete() => _tracker.Change(changes => _tracker.Timeline.EndSave(_pending, isWritten: true, changes));

	/// <summary>Ends a save that was not completed.</summary>
	/// <remarks>
	/// The history forgets the saved point then, because the file can hold a part of what was written.
	/// </remarks>
	public void Dispose() => _tracker.Change(changes => _tracker.Timeline.EndSave(_pending, isWritten: false, changes));
}
