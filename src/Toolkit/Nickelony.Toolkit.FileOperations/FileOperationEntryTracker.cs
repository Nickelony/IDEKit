namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Holds the undo entries whose step has not ended, and tells each one when the history recorded, undid or redid the step.
/// </summary>
/// <remarks>
/// A group records its step when it ends, and an undo or a redo of a step runs its entries one after the other, so the
/// disk is as the step leaves it only once the history reports the step.
/// </remarks>
internal sealed class FileOperationEntryTracker
{
	private readonly object _syncRoot = new();
	private readonly List<FileOperationUndoEntry> _waiting = [];

	/// <summary>Creates a tracker.</summary>
	/// <param name="history">The history that the entries are recorded in.</param>
	internal FileOperationEntryTracker(UndoHistory history) => history.StepChanged += HandleStepChanged;

	/// <summary>Adds an entry that an operation, an undo or a redo ran.</summary>
	internal void Add(FileOperationUndoEntry entry)
	{
		lock (_syncRoot)
		{
			if (!_waiting.Contains(entry))
				_waiting.Add(entry);
		}
	}

	/// <summary>Removes an entry that left the history.</summary>
	internal void Remove(FileOperationUndoEntry entry)
	{
		lock (_syncRoot)
			_ = _waiting.Remove(entry);
	}

	private void HandleStepChanged(object? sender, StepChangedEventArgs e)
	{
		if (e.Kind is not (UndoStepChangeKind.Recorded or UndoStepChangeKind.Undone or UndoStepChangeKind.Redone))
			return;

		FileOperationUndoEntry[] ended;

		lock (_syncRoot)
		{
			ended = [.. _waiting.Where(entry => Covers(e.Step.Places, entry.Places))];
			_ = _waiting.RemoveAll(entry => ended.Contains(entry));
		}

		foreach (FileOperationUndoEntry entry in ended)
			entry.NoteStepEnd(isUndone: e.Kind == UndoStepChangeKind.Undone);
	}

	// The places of a step are those of all its entries, so a step that does not cover an entry is another one.
	private static bool Covers(UndoPlaces step, UndoPlaces entry)
	{
		return step.IsEverything
			|| (
				!entry.IsEverything
				&& entry.Paths.All(path => step.Paths.Any(covering => path == covering || path.StartsWith(covering + '/', StringComparison.Ordinal)))
			);
	}
}
