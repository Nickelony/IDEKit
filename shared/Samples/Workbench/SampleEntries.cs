using System.IO;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>Creates, renames and deletes the files and folders of the explorer, through the document store so that the open tabs follow.</summary>
internal sealed class SampleEntries
{
	private readonly string _root;
	private readonly SampleExplorer _explorer;
	private readonly SampleDocuments _documents;
	private readonly SampleTabs _tabs;
	private readonly SampleDocumentPersister _operations;
	private readonly IBookmarkStore _bookmarks;
	private readonly SampleStatusBar _statusBar;

	/// <param name="root">The open folder, which an entry without a folder falls back to.</param>
	/// <param name="explorer">The tree that is read again after each change.</param>
	/// <param name="documents">The store that renames and deletes the documents.</param>
	/// <param name="tabs">Opens the tab of a new file and closes the tabs of a deleted one.</param>
	/// <param name="operations">Saves a new file, which creates it on disk.</param>
	/// <param name="bookmarks">Carries the bookmarks of a renamed document over to its new path.</param>
	/// <param name="statusBar">Receives the outcome of each change.</param>
	internal SampleEntries(
		string root,
		SampleExplorer explorer,
		SampleDocuments documents,
		SampleTabs tabs,
		SampleDocumentPersister operations,
		IBookmarkStore bookmarks,
		SampleStatusBar statusBar
	)
	{
		_root = root;
		_explorer = explorer;
		_documents = documents;
		_tabs = tabs;
		_operations = operations;
		_bookmarks = bookmarks;
		_statusBar = statusBar;
	}

	/// <summary>Returns the folder of the active document, or the open folder when no tab is open or the document has no file.</summary>
	internal string ActiveFolder() =>
		_tabs.ActivePane is { IsUntitled: false } pane ? Path.GetDirectoryName(pane.FilePath) ?? _root : _root;

	/// <summary>Creates an empty file in a folder and opens it.</summary>
	internal async Task CreateFileAsync(string folder, string name)
	{
		string path = Path.Combine(folder, name.Trim());

		if (File.Exists(path) || Directory.Exists(path))
		{
			_statusBar.Report($"{name} already exists");
			return;
		}

		// The store opens a missing file as a new document, and the save writes it.
		SamplePane pane = await _tabs.OpenAsync(path);
		await _operations.SaveAsync(pane);
		_explorer.Refresh();
	}

	/// <summary>Creates a folder.</summary>
	internal void CreateFolder(string folder, string name)
	{
		Directory.CreateDirectory(Path.Combine(folder, name.Trim()));
		_explorer.Refresh();
	}

	/// <summary>Renames a file or a folder through the store, and the tabs and the bookmarks of every document it renames follow it.</summary>
	internal async Task RenameEntryAsync(string path, string newName)
	{
		string newPath = Path.Combine(Path.GetDirectoryName(path) ?? _root, newName.Trim());
		bool isFolder = Directory.Exists(path);
		string outcome = isFolder ? await _documents.RenameFolderAsync(path, newPath) : await _documents.RenameFileAsync(path, newPath);

		if (outcome == "Renamed" && !MoveBookmarks(path, newPath, isFolder))
			outcome += "; some bookmarks stayed under the old name";

		_explorer.Refresh();
		_statusBar.Report($"Rename of {Path.GetFileName(path)}: {outcome}");
	}

	/// <summary>
	/// Moves a file or a folder into the trash through the store, closes the tabs of every document it removes, and clears the bookmarks
	/// that the store holds for them.
	/// </summary>
	internal async Task DeleteEntryAsync(string path)
	{
		bool isFolder = Directory.Exists(path);

		// The files of a folder are listed before the delete moves them away, because their bookmark entries go with them.
		List<string> removedFiles = isFolder ? [.. Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)] : [path];
		string outcome = isFolder ? await _documents.DeleteFolderAsync(path) : await _documents.DeleteFileAsync(path);

		if (outcome == "Deleted")
		{
			// The coordinator closed and detached the view of every document the delete removed, so a tab whose view is not tracked has nothing to show.
			foreach (SamplePane pane in _tabs.Panes.Where(pane => !_documents.IsViewAttached(pane.View)).ToList())
				_tabs.RemovePane(pane);

			foreach (MarkdownPreviewView preview in _tabs.Previews.Where(preview => !_documents.IsViewAttached(preview)).ToList())
				_tabs.ClosePreview(preview);

			if (!ClearBookmarks(removedFiles))
				outcome += "; some bookmarks stayed";
		}

		_explorer.Refresh();
		_statusBar.Report($"Delete of {Path.GetFileName(path)}: {outcome}");
	}

	// A deleted document leaves its entry in the store, and a document that later takes its name would inherit it, so the entry is cleared by
	// saving the empty set. A file with no entry costs one read of the state file.
	private bool ClearBookmarks(IEnumerable<string> removedFiles)
	{
		bool cleared = true;

		foreach (string file in removedFiles)
			cleared &= _bookmarks.TrySave(DocumentUri.FromLocalPath(file), []);

		return cleared;
	}

	// A document with nothing stored renames successfully in the store and leaves nothing under the new name, so only a failed store call makes
	// the result false. A folder carries the bookmarks of each file that it now holds, whether or not a tab shows the file.
	private bool MoveBookmarks(string path, string newPath, bool isFolder)
	{
		if (!isFolder)
			return _bookmarks.TryRename(DocumentUri.FromLocalPath(path), DocumentUri.FromLocalPath(newPath));

		bool moved = true;

		foreach (string file in Directory.EnumerateFiles(newPath, "*", SearchOption.AllDirectories))
		{
			moved &= _bookmarks.TryRename(
				DocumentUri.FromLocalPath(
					LocalPath.Rebase(
						normalizedPath: file,
						normalizedSourceDirectory: newPath,
						destinationDirectory: path,
						comparison: SampleDocuments.PathComparison
					)
				),

				DocumentUri.FromLocalPath(file)
			);
		}

		return moved;
	}
}
