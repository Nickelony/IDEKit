using System.IO;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Samples;

/// <summary>Keeps the documents of the tabs in step with their files: it saves, reverts and closes them, and follows a change on disk.</summary>
/// <remarks>
/// A tab with unsaved changes closes only after the window answered what to do with them, through <see cref="DecideSaveAsync"/>.
/// </remarks>
internal sealed class SampleDocumentPersister
{
	private readonly SampleTabs _tabs;
	private readonly SampleDocuments _documents;
	private readonly SampleStatusBar _statusBar;
	private readonly string _settingsPath;

	/// <param name="tabs">Holds the panes whose documents the operations act on.</param>
	/// <param name="documents">The store that writes and reverts the documents.</param>
	/// <param name="statusBar">Receives the outcome of each operation.</param>
	/// <param name="settingsPath">The settings file, whose save applies its values.</param>
	internal SampleDocumentPersister(SampleTabs tabs, SampleDocuments documents, SampleStatusBar statusBar, string settingsPath)
	{
		_tabs = tabs;
		_documents = documents;
		_statusBar = statusBar;
		_settingsPath = settingsPath;

		documents.DiskTextApplied += (_, e) => ApplyDiskText(e.Path, e.Text);
		documents.EditorTextWritten += (_, e) => MarkWritten(e.Path, e.Text);
	}

	/// <summary>
	/// Asks whether to save a tab with unsaved changes that closes; the window shows the question, and without one the changes are dropped.
	/// </summary>
	internal Func<SamplePane, Task<SampleSaveDecision>> DecideSaveAsync { get; set; } = _ => Task.FromResult(SampleSaveDecision.Discard);

	/// <summary>
	/// Asks whether to save the documents with unsaved changes when the window closes; the window shows the question, and without one the changes
	/// are dropped.
	/// </summary>
	/// <remarks>
	/// The question covers every such document at once, so a window with one document asks the question
	/// of a closing tab instead, through <see cref="DecideSaveAsync"/>.
	/// </remarks>
	internal Func<IReadOnlyList<SamplePane>, Task<SampleSaveDecision>> DecideSaveAllAsync { get; set; } =
		_ => Task.FromResult(SampleSaveDecision.Discard);

	/// <summary>
	/// Asks for the file that a document without one is saved as; the window shows the question, and without one no file is chosen.
	/// </summary>
	/// <remarks>
	/// A save, a save all and the question of a closing tab route an untitled document here. The answer is a path, or <see langword="null"/> when
	/// the person canceled, and the document stays untitled then.
	/// </remarks>
	internal Func<SamplePane, Task<string?>> ChooseSavePathAsync { get; set; } = _ => Task.FromResult<string?>(null);

	/// <summary>Writes the pane's text to its file and makes it the baseline of the change markers.</summary>
	/// <param name="pane">The pane whose document is saved.</param>
	/// <param name="format">The encoding and the byte-order mark to save with, or <see langword="null"/> to keep those of the document.</param>
	/// <returns><see langword="true"/> when the file was written; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// Saving the settings file applies its values. A save that fails reports the outcome and the failure code of the store. A document without a
	/// file is saved as the file that <see cref="ChooseSavePathAsync"/> answers.
	/// </remarks>
	internal async Task<bool> SaveAsync(SamplePane? pane, TextFileFormat? format = null)
	{
		if (pane is null)
			return false;

		if (await WriteAsync(pane, format) is not { } failure)
			return true;

		_statusBar.Report(failure);

		return false;
	}

	// Answers why the file was not written, or null when it was, so a caller chooses how the failure reaches the user.
	internal async Task<string?> WriteAsync(SamplePane pane, TextFileFormat? format = null)
	{
		if (pane.IsUntitled)
			return await WriteUntitledAsync(pane);

		// A Markdown line that ends in two spaces breaks, so the trimming leaves Markdown alone.
		if (_tabs.Settings.TrimTrailingWhitespace && pane.Session.Kind != SampleDocumentKind.Markdown)
			pane.Session.Editing.TrimTrailingWhitespace();

		DocumentCommitResult? committed = await _documents.CommitAsync(pane.FilePath, format);

		if (committed is not { Outcome: DocumentCommitOutcome.Committed, Snapshot: { } written })
		{
			string reason = Describe(committed?.Outcome, committed?.Failure);

			_statusBar.NotifyFormatChanged();

			return format is { } failedFormat
				? $"Could not save {pane.Title} as {failedFormat.EncodingDisplayName}: {reason}"
				: $"Could not save {pane.Title}: {reason}";
		}

		string text = written.Content;

		foreach (SamplePane view in _tabs.Panes.Showing(pane.FilePath))
			view.Session.LineStatus.MarkSaved(text);

		if (SampleDocuments.PathComparer.Equals(pane.FilePath, _settingsPath) && SampleSettings.FromJson(text) is { } settings)
		{
			_tabs.ApplySettings(settings);
			_tabs.SetTheme(settings.Theme);
		}

		_statusBar.Report(format is { } savedFormat ? $"Saved {pane.Title} as {savedFormat.EncodingDisplayName}" : $"Saved {pane.Title}");
		_statusBar.NotifyFormatChanged();

		return null;
	}

	/// <summary>Writes the pane's text to a file that does not exist yet, and the document, with every tab that shows it, takes that file.</summary>
	/// <param name="pane">The pane whose document is saved.</param>
	/// <param name="path">The full path of the file to write.</param>
	/// <returns>Why the file was not written, or <see langword="null"/> when it was.</returns>
	/// <remarks>
	/// The write is atomic and keeps the file of a document that had one, so only the new file holds the text. The tabs follow at once: their
	/// title, path and language session are those of the new file when the call returns.
	/// </remarks>
	internal async Task<string?> WriteAsAsync(SamplePane pane, string path)
	{
		string title = pane.Title;
		string newName = Path.GetFileName(path);

		// A Markdown line that ends in two spaces breaks, so the trimming leaves Markdown alone.
		if (_tabs.Settings.TrimTrailingWhitespace && SampleFiles.KindOf(path) != SampleDocumentKind.Markdown)
			pane.Session.Editing.TrimTrailingWhitespace();

		DocumentSaveAsResult? saved = await _documents.SaveAsAsync(pane.FilePath, path);

		if (saved is not { Outcome: DocumentSaveAsOutcome.SavedAs, Snapshot: { } written })
		{
			_statusBar.NotifyFormatChanged();
			return $"Could not save {title} as {newName}: {Describe(saved?.Outcome, saved?.Failure)}";
		}

		_tabs.FollowRenamedDocument(written.DocumentKey);

		foreach (SamplePane view in _tabs.Panes.Where(view => view.View.DocumentKey == written.DocumentKey))
			view.Session.LineStatus.MarkSaved(written.Content);

		_statusBar.Report($"Saved {title} as {newName}");
		_statusBar.NotifyFormatChanged();

		return null;
	}

	/// <summary>Asks for a file and saves the active document as it, as the Save as command of the menu does.</summary>
	/// <exception cref="CommandUnavailableException">No tab is open, or the file was not written.</exception>
	/// <remarks>
	/// A canceled question completes the command and changes nothing.
	/// </remarks>
	internal async Task SaveAsWithPromptAsync()
	{
		SamplePane pane = _tabs.RequirePane();

		if (await ChooseSavePathAsync(pane) is not { } path)
			return;

		if (await WriteAsAsync(pane, path) is { } failure)
			throw new CommandUnavailableException(failure);
	}

	/// <summary>Saves every document with unsaved changes, and answers the files it wrote.</summary>
	/// <exception cref="CommandUnavailableException">A file was not written. The others were, and the message names each failure.</exception>
	internal async Task<IReadOnlyList<string>> SaveAllAsync()
	{
		List<string> written = [];
		List<string> failures = [];

		foreach (
			SamplePane pane in _tabs.Panes.Where(pane => pane.View.IsDirty).DistinctBy(pane => pane.FilePath, SampleDocuments.PathComparer).ToList()
		)
		{
			if (await WriteAsync(pane) is { } failure)
				failures.Add(failure);
			else
				written.Add(pane.FilePath);
		}

		return failures.Count == 0 ? written : throw new CommandUnavailableException(string.Join(" ", failures));
	}

	/// <summary>Closes a tab, first asking what to do with unsaved changes when no other tab shows the document.</summary>
	/// <returns>
	/// <see langword="true"/> when the tab closed; otherwise, <see langword="false"/> because the answer or a failed save kept it open.
	/// </returns>
	/// <remarks>
	/// A tab that stays open says why in the status line.
	/// </remarks>
	internal async Task<bool> CloseAsync(SamplePane pane)
	{
		if (await CloseCoreAsync(pane) is not { } reason)
			return true;

		_statusBar.Report(reason);

		return false;
	}

	/// <summary>Asks once what to do with the unsaved changes of every document when the window closes.</summary>
	/// <returns>
	/// <see langword="true"/> when the window may close; otherwise, <see langword="false"/> because the answer or a failed save kept it open.
	/// </returns>
	/// <remarks>
	/// A document with several views counts once. Saving writes each document through the path of a closing tab, and the first save that fails keeps
	/// the window open, so no text is lost.
	/// </remarks>
	internal async Task<bool> ConfirmCloseAsync()
	{
		List<SamplePane> dirty = [.. _tabs.Panes.Where(pane => pane.View.IsDirty).DistinctBy(pane => pane.FilePath, SampleDocuments.PathComparer)];

		if (dirty.Count == 0)
			return true;

		switch (dirty.Count == 1 ? await DecideSaveAsync(dirty[0]) : await DecideSaveAllAsync(dirty))
		{
			case SampleSaveDecision.Cancel:
				return false;

			case SampleSaveDecision.Save:
				foreach (SamplePane pane in dirty)
				{
					if (!await SaveAsync(pane))
						return false;
				}

				return true;

			default:
				return true;
		}
	}

	internal async Task<ClosedFile> CloseTabAsync(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		var closed = new ClosedFile(pane.FilePath, pane.Title);

		// A tab that stays open ends the run as unavailable, so a caller with no window does not read a completed run.
		if (await CloseCoreAsync(pane) is { } reason)
			throw new CommandUnavailableException(reason);

		return closed;
	}

	// Drops the unsaved changes of a document, in every tab that shows it, and answers the document as it is on disk.
	internal async Task<ChangedDocument> RevertDocumentAsync(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		if (!await _documents.RevertAsync(pane.FilePath))
			throw new CommandUnavailableException($"Could not revert {pane.Title}.");

		_statusBar.Report($"Reverted {pane.Title}");

		return new ChangedDocument(pane.FilePath, _documents.GetVersion(pane.FilePath), pane.Editor.Document.TextLength);
	}

	// The command that a key, a menu item and an agent run. A command returns its failure, so a save that fails is Unavailable and never Completed.
	internal CommandDescriptor CreateSaveCommand()
	{
		return CommandDescriptor
			.Create<DocumentArguments, SavedFile>(
				SampleCommandIds.Save,
				CommandKind.Action,

				async (arguments, _, _) =>
				{
					SamplePane pane = _tabs.RequireDocument(arguments.Path);

					if (await WriteAsync(pane) is { } failure)
						throw new CommandUnavailableException(failure);

					return new SavedFile(pane.FilePath, _documents.GetVersion(pane.FilePath));
				}
			)
			.WithTitle("Save")
			.WithCategory("File")
			.WithDescription(
				"Writes an open document to its file and returns its path and version. Edits leave the file unsaved, so save when the changes are final. "
					+ "A save that fails is unavailable, with the reason."
			);
	}

	// The command that the Save as window runs once it has collected the file. The command that opens the window is Interactive, and this one is an
	// Action that a script or an agent can run, because a command never opens a window itself.
	internal CommandDescriptor CreateSaveAsToCommand()
	{
		return CommandDescriptor
			.Create<SaveAsToArguments, SavedFile>(
				SampleCommandIds.SaveAsTo,
				CommandKind.Action,

				async (arguments, _, _) =>
				{
					SamplePane pane = _tabs.RequireDocument(arguments.Path);

					if (await WriteAsAsync(pane, _tabs.ResolvePath(arguments.ToPath)) is { } failure)
						throw new CommandUnavailableException(failure);

					return new SavedFile(pane.FilePath, _documents.GetVersion(pane.FilePath));
				}
			)
			.WithTitle("Save as to")
			.WithCategory("File")
			.WithDescription(
				"Writes an open document to a new file, and the document takes that file: its tab, path and language features follow. Call it to give an untitled "
					+ "document a file, and read the path from the answer. The file must not exist, and a failure is unavailable, with the reason."
			);
	}

	internal CommandDescriptor CreateSaveAllCommand()
	{
		return CommandDescriptor
			.Create<SavedFiles>(SampleCommandIds.SaveAll, CommandKind.Action, async (_, _) => new SavedFiles(await SaveAllAsync()))
			.WithTitle("Save all")
			.WithCategory("File")
			.WithDescription("Writes every document with unsaved changes and returns the paths it wrote. Prefer file.save to write one document.");
	}

	// The outcome and the failure code of a store result, or the reason a view gave no result: a view held back its text, or the document is not tracked.
	internal static string Describe(object? outcome, DocumentOperationFailure? failure)
	{
		return outcome is null ? "a view holds back its text"
			: failure is null ? outcome.ToString()!
			: $"{outcome} ({failure.Code})";
	}

	/// <summary>Makes the text of a file the baseline of the change markers of every tab that shows it, unless the user typed meanwhile.</summary>
	internal void MarkWritten(string path, string text)
	{
		// The editor text is on disk now, so it is the new baseline of the change markers unless the user typed meanwhile.
		foreach (SamplePane pane in _tabs.Panes.Showing(path).Where(pane => !_tabs.IsStopped && pane.Editor.Text == text))
			pane.Session.LineStatus.MarkSaved(text);
	}

	// Answers why the tab stays open, or null when it closed, so a caller chooses how the reason reaches the user.
	private async Task<string?> CloseCoreAsync(SamplePane pane)
	{
		bool isLastView = !_tabs.Panes.Any(other => other != pane && SampleDocuments.PathComparer.Equals(other.FilePath, pane.FilePath));

		if (isLastView && pane.View.IsDirty)
		{
			switch (await DecideSaveAsync(pane))
			{
				case SampleSaveDecision.Cancel:
					return $"{pane.Title} stays open: its unsaved changes were kept.";

				case SampleSaveDecision.Save:
					if (await WriteAsync(pane) is { } failure)
						return failure;

					break;

				default:
					await _documents.RevertAsync(pane.FilePath);
					break;
			}
		}

		_tabs.RemovePane(pane);

		// An untitled document has nothing to reopen, so its last tab takes the document away, and its name is free again.
		if (isLastView && pane.IsUntitled)
			await _documents.ReleaseAsync(pane.FilePath);

		return null;
	}

	// An untitled document is saved as the file the window chooses for it; with no choice it stays untitled and the tab stays open.
	private async Task<string?> WriteUntitledAsync(SamplePane pane)
	{
		return await ChooseSavePathAsync(pane) is { } path
			? await WriteAsAsync(pane, path)
			: $"Could not save {pane.Title}: no file was chosen. Run {SampleCommandIds.SaveAsTo} with a path to give it one.";
	}

	private void ApplyDiskText(string path, string text)
	{
		if (_tabs.IsStopped || _tabs.Panes.Find(path) is not { } pane)
			return;

		// The view already put the text in the editor. Text typed after the reload read the editor differs from it and is not on disk yet.
		if (pane.Editor.Text != text)
		{
			_statusBar.Report($"{pane.Title} changed on disk; the editor kept the text typed meanwhile");
			return;
		}

		foreach (SamplePane view in _tabs.Panes.Showing(path))
			view.Session.LineStatus.MarkSaved(text);

		_statusBar.Report($"{pane.Title} changed on disk and was reloaded");
		_statusBar.NotifyFormatChanged();
	}
}
