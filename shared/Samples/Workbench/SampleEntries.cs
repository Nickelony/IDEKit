using System.IO;

namespace Nickelony.Samples;

/// <summary>Creates, renames and deletes the files and folders of the explorer, through the document store so that the open tabs follow.</summary>
internal sealed class SampleEntries
{
	private readonly string _root;
	private readonly SampleExplorer _explorer;
	private readonly SampleDocuments _documents;
	private readonly SampleTabs _tabs;
	private readonly SampleDocumentPersister _operations;
	private readonly SampleStatusBar _statusBar;

	/// <param name="root">The open folder, which an entry without a folder falls back to.</param>
	/// <param name="explorer">The tree that is read again after each change.</param>
	/// <param name="documents">The store that renames and deletes the documents.</param>
	/// <param name="tabs">Opens the tab of a new file and closes the tabs of a deleted one.</param>
	/// <param name="operations">Saves a new file, which creates it on disk.</param>
	/// <param name="statusBar">Receives the outcome of each change.</param>
	internal SampleEntries(
		string root,
		SampleExplorer explorer,
		SampleDocuments documents,
		SampleTabs tabs,
		SampleDocumentPersister operations,
		SampleStatusBar statusBar
	)
	{
		_root = root;
		_explorer = explorer;
		_documents = documents;
		_tabs = tabs;
		_operations = operations;
		_statusBar = statusBar;
	}

	/// <summary>Returns the folder of the active document, or the open folder when no tab is open.</summary>
	internal string ActiveFolder() => _tabs.ActivePane is { } pane ? Path.GetDirectoryName(pane.FilePath) ?? _root : _root;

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

	/// <summary>Renames a file or a folder through the store, and the tabs of every document it renames follow it.</summary>
	internal async Task RenameEntryAsync(string path, string newName)
	{
		string newPath = Path.Combine(Path.GetDirectoryName(path) ?? _root, newName.Trim());
		string outcome = Directory.Exists(path) ? await _documents.RenameFolderAsync(path, newPath) : await _documents.RenameFileAsync(path, newPath);

		_explorer.Refresh();
		_statusBar.Report($"Rename of {Path.GetFileName(path)}: {outcome}");
	}

	/// <summary>Moves a file or a folder into the trash through the store, and closes the tabs of every document it removes.</summary>
	internal async Task DeleteEntryAsync(string path)
	{
		string outcome = Directory.Exists(path) ? await _documents.DeleteFolderAsync(path) : await _documents.DeleteFileAsync(path);

		if (outcome == "Deleted")
		{
			// The coordinator closed and detached the view of every document the delete removed, so a tab whose view is not tracked has nothing to show.
			foreach (SamplePane pane in _tabs.Panes.Where(pane => !_documents.IsViewAttached(pane.View)).ToList())
				_tabs.RemovePane(pane);

			foreach (MarkdownPreviewView preview in _tabs.Previews.Where(preview => !_documents.IsViewAttached(preview)).ToList())
				_tabs.ClosePreview(preview);
		}

		_explorer.Refresh();
		_statusBar.Report($"Delete of {Path.GetFileName(path)}: {outcome}");
	}
}
