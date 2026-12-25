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
		List<RenameStep> moves = [];

		for (int index = 0; index < actions.Count; index++)
		{
			if (actions[index] is FileRenameAction rename)
				moves.Add(new RenameStep(index, rename.OldPath, rename.NewPath, rename.IsFolder));
		}

		// The way back takes the same moves from their other end, the last one first.
		IEnumerable<RenameStep> movesBack = moves.Select(move => new RenameStep(-move.Order, move.To, move.From, move.IsFolder));

		ILookup<string, RenameStep> forward = moves.ToLookup(move => move.From, _pathComparison.Comparer);
		ILookup<string, RenameStep> back = movesBack.ToLookup(move => move.From, _pathComparison.Comparer);

		for (int index = 0; index < actions.Count; index++)
		{
			string before = PathBefore(actions[index]);
			string after = PathAfter(actions[index]);
			string first = Follow(before, -index, back);
			string last = Follow(after, index, forward);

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

	// The path that a file has after the moves that come after a place in their order. A move can be that of a folder above it.
	private string Follow(string path, int order, ILookup<string, RenameStep> moves)
	{
		while (FindNext(path, order, moves) is { } move)
		{
			path = LocalPath.Rebase(normalizedPath: path, normalizedSourceFolder: move.From, destinationFolder: move.To, pathComparison: _pathComparison);
			order = move.Order;
		}

		return path;
	}

	private static RenameStep? FindNext(string path, int order, ILookup<string, RenameStep> moves)
	{
		RenameStep? next = null;

		for (string? item = path; item is not null; item = Path.GetDirectoryName(item))
		{
			foreach (RenameStep move in moves[item])
			{
				if ((move.IsFolder || item == path) && move.Order > order && (next is null || move.Order < next.Order))
					next = move;
			}
		}

		return next;
	}

	/// <summary>A rename of the edit, seen in one of the two directions.</summary>
	/// <param name="Order">The place among the moves of its direction.</param>
	/// <param name="From">The path that the item leaves.</param>
	/// <param name="To">The path that the item gets.</param>
	/// <param name="IsFolder">Whether the item is a folder, with which everything inside moves.</param>
	private sealed record RenameStep(int Order, string From, string To, bool IsFolder);

	/// <summary>The file of one action.</summary>
	/// <param name="History">The history of its document, which follows it wherever it goes.</param>
	/// <param name="IsRenamed">Whether the edit itself renamed the file.</param>
	private sealed record EditedFile(UndoHistory History, bool IsRenamed);
}
