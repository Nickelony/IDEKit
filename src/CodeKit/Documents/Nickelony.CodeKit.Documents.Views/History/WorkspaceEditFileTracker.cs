using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>
/// Follows the files of one workspace edit: through the renames of the edit itself by their paths, and through every
/// later rename or save-as by the histories of their documents.
/// </summary>
/// <remarks>
/// A path names a file only while the edit runs. Afterwards, a document can move to another path while another file takes
/// the old one, so the file of an action is the one that the history of its document names.
/// </remarks>
internal sealed class WorkspaceEditFileTracker
{
	private readonly IReadOnlyList<WorkspaceEditAction> _actions;
	private readonly LocalPathComparisonPolicy _pathComparison;
	private readonly DocumentHistoryTracker _histories;
	private readonly Dictionary<string, UndoHistory> _historiesByFinalPath;

	// The paths that the edit and its undo bring the file of each history to.
	private readonly Dictionary<UndoHistory, HashSet<string>> _knownPaths = [];

	/// <param name="histories">The tracker of the histories that follow the documents.</param>
	/// <param name="pathComparison">The policy that compares the paths.</param>
	/// <param name="actions">The changes of the edit, in the order they were made.</param>
	internal WorkspaceEditFileTracker(
		DocumentHistoryTracker histories,
		LocalPathComparisonPolicy pathComparison,
		IReadOnlyList<WorkspaceEditAction> actions
	)
	{
		_histories = histories;
		_pathComparison = pathComparison;
		_actions = actions;
		_historiesByFinalPath = new Dictionary<string, UndoHistory>(pathComparison.Comparer);

		for (int index = 0; index < actions.Count; index++)
		{
			string finalPath = FinalPath(PathAfter(actions[index]), index);
			UndoHistory history = histories.GetOrCreateHistory(DocumentUri.FromLocalPath(finalPath));

			_historiesByFinalPath[finalPath] = history;

			if (!_knownPaths.TryGetValue(history, out HashSet<string>? known))
				_knownPaths[history] = known = new HashSet<string>(pathComparison.Comparer);

			known.UnionWith([finalPath, FirstPath(index), PathBefore(actions[index]), PathAfter(actions[index])]);
		}
	}

	/// <summary>The histories of the files that the edit changed.</summary>
	internal IReadOnlyList<UndoHistory> Histories => [.. _historiesByFinalPath.Values.Distinct()];

	/// <summary>Finds the path that a file has once the edit is done, whatever happens to it later.</summary>
	/// <param name="path">The path that the file has after the action at <paramref name="index"/>.</param>
	/// <param name="index">The index of the action.</param>
	internal string FinalPath(string path, int index)
	{
		for (int next = index + 1; next < _actions.Count; next++)
		{
			if (_actions[next] is FileRenameAction renamed)
				path = Move(path, renamed);
		}

		return path;
	}

	/// <summary>
	/// Finds the path that the document of an action moved to by a rename or a save-as that is no part of the edit.
	/// </summary>
	/// <param name="index">The index of the action.</param>
	/// <returns>The path; <see langword="null"/> when the document is where the edit or its undo left it.</returns>
	internal string? FindLaterPath(int index)
	{
		UndoHistory history = HistoryOf(index);

		return _histories.LocateDocument(history).LocalPath is { } current && !_knownPaths[history].Contains(current) ? current : null;
	}

	/// <summary>Whether another file took the place of the file of an action after the edit or its undo.</summary>
	/// <param name="index">The index of the action.</param>
	/// <param name="path">A path that the document of another file can have now.</param>
	internal bool IsTaken(int index, string path)
	{
		UndoHistory history = HistoryOf(index);

		return _histories.IsDisplaced(history) && _pathComparison.Comparer.Equals(_histories.LocateDocument(history).LocalPath, path);
	}

	/// <summary>
	/// Whether the edit itself renamed the file of an action, so a later move leaves no place the file can return to.
	/// </summary>
	/// <param name="index">The index of the action.</param>
	internal bool IsRenamedByTheEdit(int index) =>
		!_pathComparison.Comparer.Equals(FirstPath(index), FinalPath(PathAfter(_actions[index]), index));

	private UndoHistory HistoryOf(int index) => _historiesByFinalPath[FinalPath(PathAfter(_actions[index]), index)];

	private static string PathAfter(WorkspaceEditAction action) => action is FileRenameAction renamed ? renamed.NewPath : PathBefore(action);

	private static string PathBefore(WorkspaceEditAction action)
	{
		return action switch
		{
			TextChangeAction text => text.FilePath,
			FileCreationAction created => created.FilePath,
			FileRenameAction renamed => renamed.OldPath,
			FileDeletionAction deleted => deleted.FilePath,
			_ => throw new ArgumentOutOfRangeException(nameof(action), action, "The action is of no known kind."),
		};
	}

	// The path that the file of an action had before the edit ran.
	private string FirstPath(int index)
	{
		string path = PathBefore(_actions[index]);

		for (int previous = index - 1; previous >= 0; previous--)
		{
			if (_actions[previous] is FileRenameAction renamed)
				path = Move(path, new FileRenameAction(renamed.NewPath, renamed.OldPath, renamed.IsFolder));
		}

		return path;
	}

	/// <summary>Finds the path of a file after a rename, which can be that of a folder above it.</summary>
	internal string Move(string path, FileRenameAction rename)
	{
		(string from, string to, bool isFolder) = rename;

		if (!isFolder)
			return _pathComparison.Comparer.Equals(path, from) ? to : path;

		return LocalPath.IsFolderOrDescendant(path, from, _pathComparison)
			? LocalPath.Rebase(normalizedPath: path, normalizedSourceFolder: from, destinationFolder: to, pathComparison: _pathComparison)
			: path;
	}
}
