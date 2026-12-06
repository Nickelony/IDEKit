using System.Collections.Concurrent;
using System.IO;
using Nickelony.CodeKit.Documents.Views.FileOperations;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.FileOperations;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// Follows the file operations of the explorer in the rest of the workbench.
/// </summary>
/// <remarks>
/// It opens the tab of a new file, moves the bookmarks of a renamed document, and closes the tabs and clears the bookmarks of a
/// deleted one.
/// The participant of the library calls each hook on a pool thread, so every touch of a tab
/// goes through the dispatcher. The document store has renamed or deleted the document by then, because the file system
/// of the explorer routes those steps through it.
/// </remarks>
internal sealed class SampleExplorerHooks
{
	private readonly IUiDispatcher _dispatcher;
	private readonly SampleTabs _tabs;
	private readonly SampleDocuments _documents;
	private readonly IBookmarkStore _bookmarks;
	private readonly SampleStatusBar _statusBar;

	// The files of a folder are listed before the delete moves them away, because their bookmark entries go with them.
	private readonly ConcurrentDictionary<string, string[]> _removing = new(SampleDocuments.PathComparer);

	/// <param name="dispatcher">Runs the changes of the tabs on the UI thread.</param>
	/// <param name="tabs">Opens the tab of a new file and closes the tabs of a deleted one.</param>
	/// <param name="documents">Tells which views the store still holds after a delete.</param>
	/// <param name="bookmarks">Carries the bookmarks of a renamed document over to its new path.</param>
	/// <param name="statusBar">Receives the outcome of each change.</param>
	internal SampleExplorerHooks(
		IUiDispatcher dispatcher,
		SampleTabs tabs,
		SampleDocuments documents,
		IBookmarkStore bookmarks,
		SampleStatusBar statusBar
	)
	{
		_dispatcher = dispatcher;
		_tabs = tabs;
		_documents = documents;
		_bookmarks = bookmarks;
		_statusBar = statusBar;

		Hooks = new DocumentFileOperationHooks
		{
			Created = (step, _) => new ValueTask(OpenAsync(step.TargetPath)),
			Moved = (step, _) => new ValueTask(FollowMoveAsync(step)),
			Deleting = (step, _) => ListFiles(step.TargetPath),
			Deleted = (step, _) => new ValueTask(CompleteDeleteAsync(step.TargetPath)),
			DeleteFailed = (step, _, _) => Forget(step.TargetPath),
		};
	}

	/// <summary>The follow-ups to give the participant of the library.</summary>
	internal DocumentFileOperationHooks Hooks { get; }

	private ValueTask ListFiles(string path)
	{
		_removing[path] = Directory.Exists(path) ? [.. Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)] : [path];
		return ValueTask.CompletedTask;
	}

	private ValueTask Forget(string path)
	{
		_ = _removing.TryRemove(path, out _);
		return ValueTask.CompletedTask;
	}

	private async Task FollowMoveAsync(FileOperationStep step)
	{
		if (step is not { Overwrite: false, SourcePath: { } source })
			return;

		// The places of the history follow the file or the folder, whether or not a tab shows it.
		await _dispatcher.InvokeAsync(() => _tabs.History.FollowMove(source, step.TargetPath)).ConfigureAwait(false);
		await ReportMoveAsync(source, step.TargetPath, MoveBookmarks(source, step.TargetPath)).ConfigureAwait(false);
	}

	private async Task OpenAsync(string path)
	{
		Task? opening = null;
		await _dispatcher.InvokeAsync(() => opening = _tabs.OpenAsync(path)).ConfigureAwait(false);

		if (opening is not null)
			await opening.ConfigureAwait(false);
	}

	private async Task CompleteDeleteAsync(string path)
	{
		// The listing of a file holds the file alone, and the listing of a folder holds the files below it.
		bool isFolder =
			_removing.TryGetValue(path, out string[]? listed) && !(listed.Length == 1 && SampleDocuments.PathComparer.Equals(listed[0], path));

		// The coordinator closed and detached the view of every document the delete removed, so a tab whose view is not tracked has nothing to show.
		await _dispatcher
			.InvokeAsync(() =>
			{
				foreach (SamplePane pane in _tabs.Panes.Where(pane => !_documents.IsViewAttached(pane.View)).ToList())
					_tabs.RemovePane(pane);

				foreach (MarkdownPreviewView preview in _tabs.Previews.Where(preview => !_documents.IsViewAttached(preview)).ToList())
					_tabs.ClosePreview(preview);

				// A deleted file keeps no place in the history, and the places of the other files stay.
				_tabs.History.ForgetDeleted(path, isFolder);
			})
			.ConfigureAwait(false);

		bool cleared = true;

		if (_removing.TryRemove(path, out string[]? removedFiles))
			cleared = RemoveBookmarks(path, isFolder, removedFiles);

		await ReportAsync($"Delete of {Path.GetFileName(path)}: Deleted{(cleared ? string.Empty : "; some bookmarks stayed")}").ConfigureAwait(false);
	}

	private Task ReportMoveAsync(string source, string destination, bool bookmarksMoved)
	{
		bool isRename = SampleDocuments.PathComparer.Equals(Path.GetDirectoryName(source), Path.GetDirectoryName(destination));
		string suffix = bookmarksMoved ? string.Empty : "; some bookmarks stayed under the old name";

		return ReportAsync($"{(isRename ? "Rename" : "Move")} of {Path.GetFileName(source)}: {(isRename ? "Renamed" : "Moved")}{suffix}");
	}

	// The status bar raises an event that the window answers by changing a control, so the report runs on the UI thread.
	private Task ReportAsync(string message) => _dispatcher.InvokeAsync(() => _statusBar.Report(message));

	// A deleted document leaves its entry in the store, and a document that later takes its name would inherit it, so the entry is removed.
	// The store removes a folder in one update; a store that has no folder form answers false, and each file that the listing held then goes alone.
	private bool RemoveBookmarks(string path, bool isFolder, string[] listedFiles)
	{
		if (!isFolder)
			return _bookmarks.TryRemove(DocumentUri.FromLocalPath(path));

		if (_bookmarks.TryRemoveFolder(DocumentUri.FromLocalPath(path)))
			return true;

		bool cleared = true;

		foreach (string file in listedFiles)
			cleared &= _bookmarks.TryRemove(DocumentUri.FromLocalPath(file));

		return cleared;
	}

	// A document with nothing stored renames successfully in the store and leaves nothing under the new name, so only a failed store call makes
	// the result false. A folder carries the bookmarks of each file that it now holds, whether or not a tab shows the file, in one update of
	// the store; a store that has no folder form answers false, and each file is then renamed alone.
	private bool MoveBookmarks(string path, string newPath)
	{
		if (!Directory.Exists(newPath))
			return _bookmarks.TryRename(DocumentUri.FromLocalPath(path), DocumentUri.FromLocalPath(newPath));

		if (_bookmarks.TryRenameFolder(DocumentUri.FromLocalPath(path), DocumentUri.FromLocalPath(newPath)))
			return true;

		bool moved = true;

		foreach (string file in Directory.EnumerateFiles(newPath, "*", SearchOption.AllDirectories))
		{
			moved &= _bookmarks.TryRename(
				DocumentUri.FromLocalPath(
					LocalPath.Rebase(
						normalizedPath: file,
						normalizedSourceFolder: newPath,
						destinationFolder: path,
						pathComparison: SampleDocuments.PathComparison
					)
				),

				DocumentUri.FromLocalPath(file)
			);
		}

		return moved;
	}
}
