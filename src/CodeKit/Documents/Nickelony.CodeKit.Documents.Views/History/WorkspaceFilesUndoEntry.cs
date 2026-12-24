using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>
/// The entry of the changes that a workspace edit made to files that no recording view carries: text,
/// created files and renamed or deleted ones.
/// </summary>
/// <remarks>
/// <para>
/// The check of a group runs before any child does, so one entry checks
/// all these changes together and follows each path through the renames that came after the change. An undo answers
/// blocked when a file is not as the edit left it, and it runs the changes newest first. A redo checks that the files
/// are as they were before the edit and runs the changes in the order they were made. Either is also blocked by a file
/// that another program holds or this process may not change.
/// </para>
/// <para>
/// The text of a document that was renamed or saved as another file after the edit changes under its new name,
/// and the file that has the old name then is never touched. An undo or a redo that would create, rename or delete such
/// a document answers blocked until the document has its name back.
/// </para>
/// <para>
/// The entry reads and changes files through the store, and it closes the documents its run opened when it left
/// them clean and shown by no view, so no result carries a list of opened documents. A failure after the first
/// change sets a barrier, because the files are then in no state that an entry describes, and a cancellation counts
/// only before the first change for the same reason.
/// </para>
/// </remarks>
internal sealed class WorkspaceFilesUndoEntry : IUndoEntry
{
	private readonly IDocumentViewCoordinator _coordinator;

	private readonly DocumentOpenOptions _existingOnly;
	private readonly DocumentOpenOptions _creating;

	private readonly LocalPathComparisonPolicy _pathComparison;
	private readonly IReadOnlyList<WorkspaceEditAction> _actions;
	private readonly WorkspaceEditFileTracker _files;
	private readonly DocumentHistoryTracker _histories;

	internal WorkspaceFilesUndoEntry(
		IDocumentViewCoordinator coordinator,
		DocumentHistoryTracker histories,
		DocumentOpenOptions? openOptions,
		string description,
		IReadOnlyList<WorkspaceEditAction> actions
	)
	{
		DocumentOpenOptions options = openOptions ?? DocumentOpenOptions.Default;

		_coordinator = coordinator;
		_existingOnly = options with { CreateIfMissing = false };
		_creating = options with { CreateIfMissing = true };
		_pathComparison = coordinator.Documents.Options.IdentityPolicy.DefaultPathComparison;
		_actions = actions;
		_files = new WorkspaceEditFileTracker(histories, _pathComparison, actions);
		_histories = histories;

		Description = description;
	}

	/// <inheritdoc/>
	public string Description { get; }

	/// <inheritdoc/>
	public bool ChecksContent => true;

	/// <summary>The histories of the files that the entry changes, which the entry spans.</summary>
	internal IReadOnlyList<UndoHistory> Histories => _files.Histories;

	/// <inheritdoc/>
	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => CheckAsync(redo: false, cancellationToken);

	/// <inheritdoc/>
	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => CheckAsync(redo: true, cancellationToken);

	/// <inheritdoc/>
	public ValueTask UndoAsync(CancellationToken cancellationToken) => RunAsync(redo: false, cancellationToken);

	/// <inheritdoc/>
	public ValueTask RedoAsync(CancellationToken cancellationToken) => RunAsync(redo: true, cancellationToken);

	/// <summary>Finds where a run leaves the file of a path, and with which text.</summary>
	/// <param name="path">Where the file is before the run.</param>
	/// <param name="foreseen">What is known of the text before the run, or <see langword="null"/> for nothing.</param>
	/// <param name="redo">Whether the run is a redo.</param>
	/// <returns>The path after the run, and the text when it is known then.</returns>
	internal (string Path, DocumentForecast? Foreseen) Foresee(string path, DocumentForecast? foreseen, bool redo)
	{
		foreach ((WorkspaceEditAction action, int index) in ListActions(redo))
		{
			switch (action)
			{
				case TextChangeAction text when IsPath(_files.FindLaterPath(index) ?? text.FilePath):
					foreseen = new DocumentForecast(text.AfterContent);
					break;

				case FileCreationAction created when IsPath(created.FilePath):
					foreseen = new DocumentForecast(created.Content);
					break;

				case FileDeletionAction deleted when IsPath(deleted.FilePath):
					foreseen = new DocumentForecast(Text: null);
					break;

				case FileRenameAction renamed when foreseen is not { Text: null }:
					path = _files.Move(path, renamed);
					break;
			}
		}

		return (path, foreseen);

		bool IsPath(string changed) => _pathComparison.Comparer.Equals(path, changed);
	}

	private async ValueTask<UndoReadiness> CheckAsync(bool redo, CancellationToken cancellationToken)
	{
		List<DocumentUri> opened = [];

		try
		{
			return await FindRefusalAsync(redo, opened, cancellationToken).ConfigureAwait(false) is { } reason
				? UndoReadiness.Blocked(reason)
				: UndoReadiness.Ready;
		}
		finally
		{
			await CloseOpenedAsync(opened).ConfigureAwait(false);
		}
	}

	private async ValueTask RunAsync(bool redo, CancellationToken cancellationToken)
	{
		// The token ends the run before the first change only, because files that a canceled run left half changed match no step.
		cancellationToken.ThrowIfCancellationRequested();

		RunState run = new();

		try
		{
			foreach ((WorkspaceEditAction action, int index) in ListActions(redo))
			{
				DocumentOperationFailure? failure = await (
					action switch
					{
						TextChangeAction text => WriteTextAsync(text, _files.FindLaterPath(index) ?? text.FilePath, run),
						FileCreationAction created => CreateFileAsync(created, run),
						FileRenameAction renamed => RenameAsync(renamed, run),
						FileDeletionAction deleted => DeleteFileAsync(deleted, run),
						_ => throw new InvalidOperationException("The action is of no known kind."),
					}
				).ConfigureAwait(false);

				if (failure is null)
					continue;

				// The step stays while the files are as the check found them.
				throw run.HasChanged ? new IOException(failure.Message) : new UndoRefusedException(UndoReadiness.Blocked(failure.Message));
			}
		}
		finally
		{
			await CloseOpenedAsync(run.Opened).ConfigureAwait(false);
		}
	}

	// The changes in the order in which a run makes them, each with the index of the change of the edit that it repeats or takes back.
	private IEnumerable<(WorkspaceEditAction Action, int Index)> ListActions(bool redo)
	{
		IEnumerable<(WorkspaceEditAction Action, int Index)> actions = _actions.Select((action, index) => (action, index));
		return redo ? actions : actions.Reverse().Select(one => (one.Action.Invert(), one.Index));
	}

	// Returns why the changes cannot run now, or null when each one will find its file as it was made for. Nothing changes.
	private async Task<string?> FindRefusalAsync(bool redo, List<DocumentUri> opened, CancellationToken cancellationToken)
	{
		WorkspaceEditForecast files = new(_pathComparison);
		string since = redo ? "since the undo" : "after the edit";

		foreach ((WorkspaceEditAction action, int index) in ListActions(redo))
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (FindMoveRefusal(index) is { } moved)
				return moved;

			switch (action)
			{
				case TextChangeAction text:
					string path = _files.FindLaterPath(index) ?? text.FilePath;

					if (await FindTextRefusalAsync(path, text.BeforeContent, index).ConfigureAwait(false) is { } changed)
						return changed;

					if (files.Find(path) is { } written)
					{
						if (SavesText(text, DocumentUri.FromLocalPath(path)) && await FindHeldAsync(written, isRewritten: true).ConfigureAwait(false) is { } heldText)
							return heldText;

						written.Text = text.AfterContent;
					}

					break;

				case FileCreationAction created:
					if (FindPlaceRefusal(created.FilePath) is { } taken)
						return taken;

					files.Create(created.FilePath, created.Content);
					break;

				case FileRenameAction renamed:
					if (FindFile(renamed.OldPath, index) is not { } movedFile)
						return Gone(renamed.OldPath);

					if (await FindHeldAsync(movedFile, isRewritten: false).ConfigureAwait(false) is { } heldMove)
						return heldMove;

					// A rename that only changes the case finds the file itself at its new name.
					if (!files.IsSame(renamed.OldPath, renamed.NewPath) && FindPlaceRefusal(renamed.NewPath) is { } occupied)
						return occupied;

					files.Move(renamed);
					break;

				case FileDeletionAction deleted:
					if (await FindTextRefusalAsync(deleted.FilePath, deleted.Content, index).ConfigureAwait(false) is { } edited)
						return edited;

					if (files.Find(deleted.FilePath) is { } last && await FindHeldAsync(last, isRewritten: true).ConfigureAwait(false) is { } heldFile)
						return heldFile;

					files.Delete(deleted.FilePath);
					break;
			}
		}

		return null;

		// A file that another document brought to the path is not the one of the change, however alike they are.
		WorkspaceEditForecast.FileState? FindFile(string path, int index) =>
			files.Find(path) is { } file && !(file.DiskPath is { } diskPath && _files.IsTaken(index, diskPath)) ? file : null;

		string Gone(string path) => $"'{Path.GetFileName(path)}' was renamed or deleted {since}.";

		string? FindPlaceRefusal(string path)
		{
			if (files.Find(path) is not null)
				return $"'{Path.GetFileName(path)}' exists {since}.";

			return Path.GetDirectoryName(path) is { Length: > 0 } folder && files.Find(folder) is null ? Gone(folder) : null;
		}

		// The changes before a refused one are made by then, and so are the entries of the step that ran before this one, so the check asks first.
		async Task<string?> FindHeldAsync(WorkspaceEditForecast.FileState file, bool isRewritten)
		{
			if (file.DiskPath is not { } diskPath)
				return null;

			string? held = await Task.Run(() => HeldItemProbe.FindHeldItem(diskPath), cancellationToken).ConfigureAwait(false);

			return held is not null ? $"'{Path.GetFileName(held)}' is in use by another program, or this program may not change it."
				: isRewritten && IsWriteProtected(diskPath) ? $"'{Path.GetFileName(diskPath)}' is read-only."
				: null;
		}

		async Task<string?> FindTextRefusalAsync(string path, string expected, int index)
		{
			if (FindFile(path, index) is not { } file)
				return Gone(path);

			if (file is { Text: null, DiskPath: { } diskPath })
				file.Text = _histories.Foresee(DocumentUri.FromLocalPath(diskPath), redo)?.Text ?? (await ReadCurrentAsync(diskPath, opened, cancellationToken).ConfigureAwait(false))?.Content;

			return file.Text is null ? Gone(path)
				: file.Text != expected ? Changed(path, since)
				: null;
		}
	}

	// A Unix-like system asks for the right to change the folder only, which the probe looked at.
	private static bool IsWriteProtected(string path) =>
		OperatingSystem.IsWindows() && File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0;

	// The user saves a text that a view shows, and a run leaves a text unsaved that the edit left unsaved.
	private bool SavesText(TextChangeAction change, DocumentUri documentUri) => change.WasSaved && _coordinator.GetAttachedViews(documentUri).Count == 0;

	private static string Changed(string path, string since) => $"'{Path.GetFileName(path)}' changed {since}.";

	// The changes before this one can have waited for a reload, so each change looks again whether its file is still what it was made for.
	private async Task<(DocumentSnapshot? Current, DocumentOperationFailure? Failure)> ReadExpectedAsync(string path, string expected, RunState run)
	{
		DocumentSnapshot? current = await ReadCurrentAsync(path, run.Opened, CancellationToken.None).ConfigureAwait(false);

		return current is null ? (null, Failure($"'{Path.GetFileName(path)}' could not be opened."))
			: current.Content != expected ? (null, Failure(Changed(path, "in the meantime")))
			: (current, null);
	}

	private async Task<DocumentOperationFailure?> WriteTextAsync(TextChangeAction change, string path, RunState run)
	{
		(DocumentSnapshot? current, DocumentOperationFailure? refused) = await ReadExpectedAsync(path, change.BeforeContent, run).ConfigureAwait(false);

		if (current is null)
			return refused;

		(DocumentSnapshot? written, DocumentOperationFailure? failure) = await ReplaceAsync(current, change.AfterContent, change.AfterFormat, run)
			.ConfigureAwait(false);

		if (written is null)
			return failure;

		return SavesText(change, written.DocumentUri) ? await SaveAsync(written).ConfigureAwait(false) : null;
	}

	private async Task<(DocumentSnapshot? Written, DocumentOperationFailure? Failure)> ReplaceAsync(
		DocumentSnapshot current,
		string content,
		TextFileFormat? format,
		RunState run
	)
	{
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await _coordinator
			.ReplaceWhenFreeAsync(new DocumentReplaceRequest(current.Identity, content, format ?? current.FileFormat), CancellationToken.None)
			.ConfigureAwait(false);

		if (replaced.StoreResult is not { Applied: true, Snapshot: { } written })
			return (null, Failure($"'{current.DisplayName}' could not change its text."));

		run.HasChanged = true;
		_histories.NoteText(written.DocumentUri, written.Content);

		return (written, null);
	}

	private async Task<DocumentOperationFailure?> SaveAsync(DocumentSnapshot snapshot)
	{
		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saved = await _coordinator
			.SaveWhenFreeAsync(new DocumentSaveRequest(snapshot.Identity, snapshot.OnDiskStamp), CancellationToken.None)
			.ConfigureAwait(false);

		return saved.StoreResult is { Outcome: DocumentSaveOutcome.Saved }
			? null
			: saved.StoreResult?.Failure ?? Failure($"'{snapshot.DisplayName}' changed its text but could not write it.");
	}

	private async Task<DocumentOperationFailure?> CreateFileAsync(FileCreationAction creation, RunState run)
	{
		string path = creation.FilePath;
		DocumentViewCoordinatorOpenResult created = await _coordinator.OpenAsync(path, _creating, CancellationToken.None).ConfigureAwait(false);

		if (created.Snapshot is not { } snapshot)
			return Failure($"'{Path.GetFileName(path)}' could not be created.");

		if (created.StoreResult is { Outcome: DocumentOpenOutcome.Opened })
			run.Opened.Add(snapshot.DocumentUri);

		if (snapshot is { ExistsOnDisk: true } or { IsDirty: true })
			return Failure($"'{snapshot.DisplayName}' exists in the meantime.");

		// A new document starts empty and clean, so the replacement makes its text a change that the save writes.
		(DocumentSnapshot? written, DocumentOperationFailure? failure) = await ReplaceAsync(snapshot, creation.Content, creation.Format, run)
			.ConfigureAwait(false);

		return written is null ? failure : await SaveAsync(written).ConfigureAwait(false);
	}

	private async Task<DocumentOperationFailure?> DeleteFileAsync(FileDeletionAction deletion, RunState run)
	{
		(DocumentSnapshot? current, DocumentOperationFailure? refused) = await ReadExpectedAsync(deletion.FilePath, deletion.Content, run)
			.ConfigureAwait(false);

		if (current is null)
			return refused;

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await _coordinator
			.DeleteWhenFreeAsync(new DocumentDeleteRequest(current.Identity, current.OnDiskStamp), CancellationToken.None)
			.ConfigureAwait(false);

		if (deleted.StoreResult is not { Outcome: DocumentDeleteOutcome.Deleted })
			return deleted.StoreResult?.Failure ?? Failure($"'{current.DisplayName}' could not be deleted.");

		run.HasChanged = true;
		return null;
	}

	private async Task<DocumentOperationFailure?> RenameAsync(FileRenameAction rename, RunState run)
	{
		(string from, string to, bool isFolder) = rename;

		if (isFolder)
		{
			DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult> movedFolder = await _coordinator
				.RenameFolderWhenFreeAsync(new DocumentFolderRenameRequest(from, to), CancellationToken.None)
				.ConfigureAwait(false);

			run.HasChanged |= movedFolder.StoreResult is { Outcome: DocumentFolderRenameOutcome.Renamed or DocumentFolderRenameOutcome.MoveStateUnknown };

			if (movedFolder.StoreResult is { Outcome: DocumentFolderRenameOutcome.Renamed })
				_histories.FollowMove(rename, [.. _files.Histories]);

			return movedFolder.StoreResult is { Outcome: DocumentFolderRenameOutcome.Renamed or DocumentFolderRenameOutcome.Unchanged }
				? null
				: movedFolder.StoreResult?.Failure ?? Failure($"The folder '{Path.GetFileName(from)}' could not be moved.");
		}

		DocumentSnapshot? current = await ReadCurrentAsync(from, run.Opened, CancellationToken.None).ConfigureAwait(false);

		if (current is null)
			return Failure($"'{Path.GetFileName(from)}' could not be opened.");

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> moved = await _coordinator
			.RenameWhenFreeAsync(new DocumentRenameRequest(current.Identity, current.OnDiskStamp, to), CancellationToken.None)
			.ConfigureAwait(false);

		run.HasChanged |= moved.StoreResult.Outcome is DocumentRenameOutcome.Renamed or DocumentRenameOutcome.MoveStateUnknown;

		if (moved.StoreResult.Outcome == DocumentRenameOutcome.Renamed)
			_histories.FollowMove(rename, [.. _files.Histories]);

		return moved.StoreResult.Outcome is DocumentRenameOutcome.Renamed or DocumentRenameOutcome.Unchanged
			? null
			: moved.StoreResult.Failure ?? Failure($"'{current.DisplayName}' could not be moved.");
	}

	// The snapshot of a file as it is now: the tracked document after its views published, or the file opened from disk. A file that is gone gives null.
	private async Task<DocumentSnapshot?> ReadCurrentAsync(string path, List<DocumentUri> opened, CancellationToken cancellationToken)
	{
		var documentUri = DocumentUri.FromLocalPath(path);

		if (!_coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? tracked))
		{
			DocumentViewCoordinatorOpenResult result = await _coordinator.OpenAsync(path, _existingOnly, cancellationToken).ConfigureAwait(false);

			if (result.Snapshot is not { } snapshot)
				return null;

			if (result.StoreResult is { Outcome: DocumentOpenOutcome.Opened })
				opened.Add(documentUri);

			tracked = snapshot;
		}

		DocumentViewCoordinatorPublicationResult published = await _coordinator
			.PublishPendingEditsAsync(documentUri, cancellationToken)
			.ConfigureAwait(false);

		return published.ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Synchronized ? published.Snapshot ?? tracked : null;
	}

	// Stops tracking a document that the run opened to read and left clean, so the store does not keep the text of a file that no view shows.
	private async Task CloseOpenedAsync(List<DocumentUri> opened)
	{
		foreach (DocumentUri documentUri in opened)
		{
			if (
				_coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? current)
				&& !current.IsDirty
				&& _coordinator.GetAttachedViews(documentUri).Count == 0
			)
			{
				_ = await _coordinator.CloseWhenFreeAsync(current, CancellationToken.None).ConfigureAwait(false);
			}
		}
	}

	// Returns why a change does not fit the document it was made to, or null when it does. A text follows its document to any name, but a file that
	// the edit created, renamed or deleted has to be where the edit or its undo left it.
	private string? FindMoveRefusal(int index)
	{
		if (_files.FindLaterPath(index) is not { } laterPath || (_actions[index] is TextChangeAction && !_files.IsRenamedByTheEdit(index)))
			return null;

		return $"A file of the edit was renamed or saved as '{Path.GetFileName(laterPath)}' later.";
	}

	private static DocumentOperationFailure Failure(string message) => new(DocumentViewOperationFailureCodes.UndoFailed, message);

	/// <summary>What a run did until now.</summary>
	private sealed class RunState
	{
		/// <summary>The documents that the run opened, which it closes at its end.</summary>
		internal List<DocumentUri> Opened { get; } = [];

		/// <summary>Whether a file or a document can be another one than at the begin of the run.</summary>
		internal bool HasChanged { get; set; }
	}
}
