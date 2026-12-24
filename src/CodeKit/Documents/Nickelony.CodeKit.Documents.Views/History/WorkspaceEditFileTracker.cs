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
	private readonly LocalPathComparisonPolicy _pathComparison;
	private readonly DocumentHistoryTracker _histories;

	// The file of each action of the edit.
	private readonly List<EditedFile> _files;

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
		_files = Track(actions);
		Histories = [.. _files.Select(file => file.History).Distinct()];
	}

	/// <summary>The histories of the files that the edit changed.</summary>
	internal IReadOnlyList<UndoHistory> Histories { get; }

	/// <summary>
	/// Finds the path that the document of an action has by a rename or a save-as that is no part of the edit.
	/// </summary>
	/// <param name="index">The index of the action.</param>
	/// <param name="files">What the entries leave that run before the edit is undone or redone.</param>
	/// <returns>The path; <see langword="null"/> when the document is where the edit or its undo left it, or nowhere.</returns>
	internal string? FindLaterPath(int index, FileForecast files)
	{
		UndoHistory history = _files[index].History;
		return _histories.Follow(files, history) is { Path: var path } && !_knownPaths[history].Contains(path) ? path : null;
	}

	/// <summary>Whether another file took the place of the file of an action after the edit or its undo.</summary>
	/// <param name="index">The index of the action.</param>
	/// <param name="path">A path that the document of another file can have now.</param>
	internal bool IsTaken(int index, string path)
	{
		UndoHistory history = _files[index].History;
		return _histories.IsDisplaced(history) && _pathComparison.Comparer.Equals(_histories.LocateDocument(history).LocalPath, path);
	}

	/// <summary>
	/// Whether the edit itself renamed the file of an action, so a later move leaves no place the file can return to.
	/// </summary>
	/// <param name="index">The index of the action.</param>
	internal bool IsRenamedByTheEdit(int index) => _files[index].IsRenamed;

	private List<EditedFile> Track(IReadOnlyList<WorkspaceEditAction> actions)
	{
		List<EditedFile> files = [];

		// A file is compared with the renames alone, because an edit with many texts has few of them.
		List<(int Index, FileRenameAction Rename)> renames = [];

		for (int index = 0; index < actions.Count; index++)
		{
			if (actions[index] is FileRenameAction rename)
				renames.Add((index, rename));
		}

		for (int index = 0; index < actions.Count; index++)
		{
			string before = PathBefore(actions[index]);
			string after = PathAfter(actions[index]);
			string first = before;
			string last = after;

			foreach ((_, FileRenameAction rename) in renames.Where(earlier => earlier.Index < index).Reverse())
				first = Move(first, new FileRenameAction(rename.NewPath, rename.OldPath, rename.IsFolder));

			foreach ((_, FileRenameAction rename) in renames.Where(later => later.Index > index))
				last = Move(last, rename);

			UndoHistory history = _histories.GetOrCreateHistory(DocumentUri.FromLocalPath(last));

			if (!_knownPaths.TryGetValue(history, out HashSet<string>? known))
				_knownPaths[history] = known = new HashSet<string>(_pathComparison.Comparer);

			known.UnionWith([first, before, after, last]);
			files.Add(new EditedFile(history, IsRenamed: !_pathComparison.Comparer.Equals(first, last)));
		}

		return files;
	}

	private static string PathAfter(WorkspaceEditAction action) => action is FileRenameAction renamed ? renamed.NewPath : PathBefore(action);

	private static string PathBefore(WorkspaceEditAction action)
	{
		return action switch
		{
			TextChangeAction text => text.FilePath,
			FileCreationAction created => created.FilePath,
			FileRenameAction renamed => renamed.OldPath,
			FileDeletionAction deleted => deleted.FilePath,
			FolderCreationAction folder => folder.FolderPath,
			FolderDeletionAction folder => folder.FolderPath,
			_ => throw new ArgumentOutOfRangeException(nameof(action), action, "The action is of no known kind."),
		};
	}

	// The path of a file after a rename, which can be that of a folder above it.
	private string Move(string path, FileRenameAction rename)
	{
		(string from, string to, bool isFolder) = rename;

		if (!isFolder)
			return _pathComparison.Comparer.Equals(path, from) ? to : path;

		return LocalPath.IsFolderOrDescendant(path, from, _pathComparison)
			? LocalPath.Rebase(normalizedPath: path, normalizedSourceFolder: from, destinationFolder: to, pathComparison: _pathComparison)
			: path;
	}

	/// <summary>The file of one action.</summary>
	/// <param name="History">The history of its document, which follows it wherever it goes.</param>
	/// <param name="IsRenamed">Whether the edit itself renamed the file.</param>
	private sealed record EditedFile(UndoHistory History, bool IsRenamed);
}
