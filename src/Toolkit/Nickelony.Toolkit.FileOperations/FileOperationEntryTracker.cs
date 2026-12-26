namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Holds the undo entries of groups whose step has not ended, and tells each one when the history recorded, undid or redid
/// the step.
/// </summary>
/// <remarks>
/// A group records its step when it ends, and an undo or a redo of a step runs its entries one after the other, so the
/// disk is as the step leaves it only once the history reports the step.
/// </remarks>
internal sealed class FileOperationEntryTracker
{
	private readonly object _syncRoot = new();
	private readonly LocalPathComparisonPolicy _pathComparison;

	// Each entry with the number of its last run, which gives the order in which the entries ran.
	private readonly Dictionary<FileOperationUndoEntry, long> _waiting = [];

	private long _runCount;

	/// <summary>Creates a tracker.</summary>
	/// <param name="history">The history that the entries are recorded in.</param>
	/// <param name="pathComparison">The policy that compares the paths.</param>
	internal FileOperationEntryTracker(UndoHistory history, LocalPathComparisonPolicy pathComparison)
	{
		_pathComparison = pathComparison;
		history.StepChanged += HandleStepChanged;
	}

	/// <summary>Adds an entry that an operation, an undo or a redo ran.</summary>
	internal void Add(FileOperationUndoEntry entry)
	{
		lock (_syncRoot)
			_waiting[entry] = _runCount++;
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
			HashSet<string> places = [.. e.Step.Places.Paths];

			// The places of a step are those of all its entries, so a step that does not cover an entry is another one.
			ended =
			[
				.. _waiting
					.Where(waiting => IsPartOf(waiting.Key.Places))
					.OrderByDescending(waiting => waiting.Value)
					.Select(waiting => waiting.Key),
			];

			Array.ForEach(ended, entry => _waiting.Remove(entry));

			bool IsPartOf(UndoPlaces entry) => e.Step.Places.IsEverything || (!entry.IsEverything && entry.Paths.All(path => Covers(places, path)));
		}

		// The next undo or redo runs the entries the other way round, and each one is judged by what those before it leave.
		bool isUndone = e.Kind == UndoStepChangeKind.Undone;
		FileForecast files = new(_pathComparison);

		foreach (FileOperationUndoEntry entry in ended)
		{
			entry.NoteStepEnd(isUndone, files);
			files = entry.Foresee(files, isRedo: isUndone);
		}
	}

	private static bool Covers(HashSet<string> places, string path)
	{
		while (!places.Contains(path))
		{
			int end = path.LastIndexOf('/');

			if (end < 0)
				return false;

			path = path[..end];
		}

		return true;
	}
}
