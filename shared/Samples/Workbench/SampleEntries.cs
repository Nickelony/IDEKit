using System.IO;
using Nickelony.Toolkit.TreeList.Files;

namespace Nickelony.Samples;

/// <summary>Creates, renames and deletes the files and folders of the explorer through its file operations, so the open tabs follow.</summary>
/// <remarks>
/// The explorer runs the same operations from its inline rename box, its keys and its drag and drop. This type serves the commands and the dialogs,
/// which name the folder or the entry themselves.
/// </remarks>
internal sealed class SampleEntries
{
	private readonly string _root;
	private readonly SampleExplorer _explorer;
	private readonly SampleTabs _tabs;
	private readonly SampleStatusBar _statusBar;

	/// <param name="root">The open folder, which an entry without a folder falls back to.</param>
	/// <param name="explorer">Runs the operations and reads the tree again after each change.</param>
	/// <param name="tabs">Names the active document, whose folder a new entry goes into.</param>
	/// <param name="statusBar">Receives the reason an operation did not run.</param>
	internal SampleEntries(string root, SampleExplorer explorer, SampleTabs tabs, SampleStatusBar statusBar)
	{
		_root = root;
		_explorer = explorer;
		_tabs = tabs;
		_statusBar = statusBar;
	}

	/// <summary>Returns the folder of the active document, or the open folder when no tab is open or the document has no file.</summary>
	internal string ActiveFolder() =>
		_tabs.ActivePane is { IsUntitled: false } pane ? Path.GetDirectoryName(pane.FilePath) ?? _root : _root;

	/// <summary>Creates an empty file in a folder and opens it; a name such as <c>a/b/c.txt</c> creates the folders it names.</summary>
	internal async Task CreateFileAsync(string folder, string name) =>
		Report(await _explorer.Service.CreateAsync(parentFolder: folder, rawInput: name, isFolder: false, cancellationToken: CancellationToken.None), $"Creating {name}");

	/// <summary>Creates a folder; a name such as <c>a/b</c> creates the folders it names.</summary>
	internal async Task CreateFolderAsync(string folder, string name) =>
		Report(await _explorer.Service.CreateAsync(parentFolder: folder, rawInput: name, isFolder: true, cancellationToken: CancellationToken.None), $"Creating {name}");

	/// <summary>Renames a file or a folder through the store, and the tabs and the bookmarks of every document it renames follow it.</summary>
	internal async Task RenameEntryAsync(string path, string newName) =>
		Report(await _explorer.Service.RenameAsync(path, newName, CancellationToken.None), $"Rename of {Path.GetFileName(path)}");

	/// <summary>
	/// Moves a file or a folder into the trash through the store, closes the tabs of every document it removes, and clears the bookmarks
	/// that the store holds for them. The undo of the explorer puts the entry back.
	/// </summary>
	internal async Task DeleteEntryAsync(string path) =>
		Report(await _explorer.Service.DeleteAsync([path], CancellationToken.None), $"Delete of {Path.GetFileName(path)}");

	// The participant reports what ran, so this reports what did not.
	private void Report(FileOperationResult result, string operation)
	{
		if (result.Outcome != FileOperationOutcome.Completed)
			_statusBar.Report($"{operation}: {result.Message ?? result.Outcome.ToString()}");
	}
}
