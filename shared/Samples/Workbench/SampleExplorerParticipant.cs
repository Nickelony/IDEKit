using System.Collections.Concurrent;
using System.IO;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TreeList.Files;

namespace Nickelony.Samples;

/// <summary>
/// Follows the file operations of the explorer in the rest of the workbench: it opens the tab of a new file, moves the bookmarks of a renamed
/// document, and closes the tabs and clears the bookmarks of a deleted one.
/// </summary>
/// <remarks>
/// The runner calls a participant on a pool thread, so every touch of a tab goes through the dispatcher. The document store has renamed or
/// deleted the document by then, because the disk of the explorer routes those steps through it.
/// </remarks>
internal sealed class SampleExplorerParticipant : IFileOperationParticipant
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
	internal SampleExplorerParticipant(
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
	}

	public ValueTask<string?> PrepareAsync(FileOperationStep operationStep, CancellationToken cancellationToken)
	{
		if (operationStep.Kind == FileOperationKind.Delete)
		{
			string path = operationStep.Path;
			_removing[path] = Directory.Exists(path) ? [.. Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)] : [path];
		}

		return ValueTask.FromResult<string?>(null);
	}

	public async ValueTask CompleteAsync(FileOperationStep operationStep, CancellationToken cancellationToken)
	{
		switch (operationStep.Kind)
		{
			case FileOperationKind.CreateFile:
				await OpenAsync(operationStep.Path).ConfigureAwait(false);
				break;

			case FileOperationKind.Move when !operationStep.Overwrite && operationStep.SourcePath is { } source:
				await ReportMoveAsync(source, operationStep.Path, MoveBookmarks(source, operationStep.Path)).ConfigureAwait(false);
				break;

			case FileOperationKind.Delete:
				await CompleteDeleteAsync(operationStep.Path).ConfigureAwait(false);
				break;
		}
	}

	public ValueTask FailedAsync(FileOperationStep operationStep, Exception failure, CancellationToken cancellationToken)
	{
		_ = _removing.TryRemove(operationStep.Path, out _);
		return ValueTask.CompletedTask;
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
		// The coordinator closed and detached the view of every document the delete removed, so a tab whose view is not tracked has nothing to show.
		await _dispatcher
			.InvokeAsync(() =>
			{
				foreach (SamplePane pane in _tabs.Panes.Where(pane => !_documents.IsViewAttached(pane.View)).ToList())
					_tabs.RemovePane(pane);

				foreach (MarkdownPreviewView preview in _tabs.Previews.Where(preview => !_documents.IsViewAttached(preview)).ToList())
					_tabs.ClosePreview(preview);
			})
			.ConfigureAwait(false);

		bool cleared = true;

		if (_removing.TryRemove(path, out string[]? removedFiles))
		{
			// A deleted document leaves its entry in the store, and a document that later takes its name would inherit it, so the entry is
			// cleared by saving the empty set. A file with no entry costs one read of the state file.
			foreach (string file in removedFiles)
				cleared &= _bookmarks.TrySave(DocumentUri.FromLocalPath(file), []);
		}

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

	// A document with nothing stored renames successfully in the store and leaves nothing under the new name, so only a failed store call makes
	// the result false. A folder carries the bookmarks of each file that it now holds, whether or not a tab shows the file.
	private bool MoveBookmarks(string path, string newPath)
	{
		if (!Directory.Exists(newPath))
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
