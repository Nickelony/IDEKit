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
/// are as they were before the edit and runs the changes in the order they were made.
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
	public async ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken)
	{
		List<DocumentUri> opened = [];

		try
		{
			return await FindUndoRefusalAsync(opened, cancellationToken).ConfigureAwait(false) is { } reason
				? UndoReadiness.Blocked(reason)
				: UndoReadiness.Ready;
		}
		finally
		{
			await CloseOpenedAsync(opened).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken)
	{
		List<DocumentUri> opened = [];

		try
		{
			return await FindRedoRefusalAsync(opened, cancellationToken).ConfigureAwait(false) is { } reason
				? UndoReadiness.Blocked(reason)
				: UndoReadiness.Ready;
		}
		finally
		{
			await CloseOpenedAsync(opened).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async ValueTask UndoAsync(CancellationToken cancellationToken)
	{
		// The token ends the run before the first change only, because files that a canceled run left half changed match no step.
		cancellationToken.ThrowIfCancellationRequested();

		List<DocumentUri> opened = [];

		try
		{
			for (int index = _actions.Count - 1; index >= 0; index--)
			{
				DocumentOperationFailure? failure = _actions[index] switch
				{
					TextChangeAction text => await WriteTextAsync(
							path: _files.FindLaterPath(index) ?? text.FilePath,
							content: text.BeforeContent,
							format: text.BeforeFormat,
							save: text.WasSaved,
							opened,
							cancellationToken: CancellationToken.None
						)
						.ConfigureAwait(false),

					FileCreationAction created => await DeleteFileAsync(created.FilePath, opened, CancellationToken.None).ConfigureAwait(false),

					FileRenameAction renamed => await RenameAsync(
							from: renamed.NewPath,
							to: renamed.OldPath,
							isFolder: renamed.IsFolder,
							opened,
							cancellationToken: CancellationToken.None
						)
						.ConfigureAwait(false),

					FileDeletionAction deleted => await CreateFileAsync(
							path: deleted.FilePath,
							content: deleted.Content,
							format: deleted.Format,
							opened,
							cancellationToken: CancellationToken.None
						)
						.ConfigureAwait(false),

					_ => null,
				};

				if (failure is not null)
					throw new IOException(failure.Message);
			}
		}
		finally
		{
			await CloseOpenedAsync(opened).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async ValueTask RedoAsync(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		List<DocumentUri> opened = [];

		try
		{
			for (int index = 0; index < _actions.Count; index++)
			{
				DocumentOperationFailure? failure = _actions[index] switch
				{
					TextChangeAction text => await WriteTextAsync(
							path: _files.FindLaterPath(index) ?? text.FilePath,
							content: text.AfterContent,
							format: null,
							save: text.WasSaved,
							opened,
							cancellationToken: CancellationToken.None
						)
						.ConfigureAwait(false),

					FileCreationAction created => await CreateFileAsync(
							path: created.FilePath,
							content: string.Empty,
							format: null,
							opened,
							cancellationToken: CancellationToken.None
						)
						.ConfigureAwait(false),

					FileRenameAction renamed => await RenameAsync(
							from: renamed.OldPath,
							to: renamed.NewPath,
							isFolder: renamed.IsFolder,
							opened,
							cancellationToken: CancellationToken.None
						)
						.ConfigureAwait(false),

					FileDeletionAction deleted => await DeleteFileAsync(deleted.FilePath, opened, CancellationToken.None).ConfigureAwait(false),
					_ => null,
				};

				if (failure is not null)
					throw new IOException(failure.Message);
			}
		}
		finally
		{
			await CloseOpenedAsync(opened).ConfigureAwait(false);
		}
	}

	// Returns why the changes cannot be taken back now, or null when every file is as the edit left it. Nothing changes.
	private async Task<string?> FindUndoRefusalAsync(List<DocumentUri> opened, CancellationToken cancellationToken)
	{
		Dictionary<string, string> expectedText = new(_pathComparison.Comparer);

		List<string> expectedPresent = [];
		List<string> expectedAbsent = [];

		for (int index = 0; index < _actions.Count; index++)
		{
			if (FindMoveRefusal(index) is { } moved)
				return moved;

			switch (_actions[index])
			{
				case TextChangeAction text:
					expectedText[_files.FindLaterPath(index) ?? _files.FinalPath(text.FilePath, index)] = text.AfterContent;
					break;

				case FileCreationAction created:
					_ = expectedText.TryAdd(_files.FinalPath(created.FilePath, index), string.Empty);
					break;

				case FileRenameAction renamed:
					expectedPresent.Add(_files.FinalPath(renamed.NewPath, index));
					expectedAbsent.Add(_files.FinalPath(renamed.OldPath, index));

					break;

				case FileDeletionAction deleted:
					expectedAbsent.Add(_files.FinalPath(deleted.FilePath, index));
					break;
			}
		}

		foreach (string path in expectedPresent)
		{
			if (!File.Exists(path) && !Directory.Exists(path))
				return $"'{Path.GetFileName(path)}' was renamed or deleted after the edit.";
		}

		foreach (string path in expectedAbsent)
		{
			if (File.Exists(path) || Directory.Exists(path))
				return $"'{Path.GetFileName(path)}' exists again after the edit.";
		}

		foreach ((string path, string expected) in expectedText)
		{
			cancellationToken.ThrowIfCancellationRequested();

			DocumentSnapshot? current = await ReadCurrentAsync(path, opened, cancellationToken).ConfigureAwait(false);

			if (current is null)
				return $"'{Path.GetFileName(path)}' was renamed or deleted after the edit.";

			if (current.Content != expected)
				return $"'{Path.GetFileName(path)}' changed after the edit.";
		}

		return null;
	}

	// Returns why the changes cannot be done again now, or null when the files are as they were before the edit. The paths follow the changes in
	// the order they ran, so a file that an earlier change created is not looked for on disk.
	private async Task<string?> FindRedoRefusalAsync(List<DocumentUri> opened, CancellationToken cancellationToken)
	{
		HashSet<string> made = new(_pathComparison.Comparer);
		HashSet<string> removed = new(_pathComparison.Comparer);

		bool Exists(string path) => made.Contains(path) || (!removed.Contains(path) && (File.Exists(path) || Directory.Exists(path)));

		for (int index = 0; index < _actions.Count; index++)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (FindMoveRefusal(index) is { } moved)
				return moved;

			switch (_actions[index])
			{
				case TextChangeAction text:
					string path = _files.FindLaterPath(index) ?? text.FilePath;

					if (!Exists(path))
						return $"'{Path.GetFileName(path)}' was renamed or deleted since the undo.";

					if (
						!made.Contains(path)
						&& await ReadCurrentAsync(path, opened, cancellationToken).ConfigureAwait(false) is { } current
						&& current.Content != text.BeforeContent
					)
					{
						return $"'{Path.GetFileName(path)}' changed since the undo.";
					}

					break;

				case FileCreationAction created:
					if (Exists(created.FilePath))
						return $"'{Path.GetFileName(created.FilePath)}' exists since the undo.";

					_ = made.Add(created.FilePath);
					_ = removed.Remove(created.FilePath);

					break;

				case FileRenameAction renamed:
					if (!Exists(renamed.OldPath))
						return $"'{Path.GetFileName(renamed.OldPath)}' was renamed or deleted since the undo.";

					if (Exists(renamed.NewPath))
						return $"'{Path.GetFileName(renamed.NewPath)}' exists since the undo.";

					_ = made.Remove(renamed.OldPath);
					_ = removed.Add(renamed.OldPath);
					_ = removed.Remove(renamed.NewPath);
					_ = made.Add(renamed.NewPath);

					break;

				case FileDeletionAction deleted:
					if (!Exists(deleted.FilePath))
						return $"'{Path.GetFileName(deleted.FilePath)}' was deleted since the undo.";

					_ = made.Remove(deleted.FilePath);
					_ = removed.Add(deleted.FilePath);

					break;
			}
		}

		return null;
	}

	private async Task<DocumentOperationFailure?> WriteTextAsync(
		string path,
		string content,
		TextFileFormat? format,
		bool save,
		List<DocumentUri> opened,
		CancellationToken cancellationToken
	)
	{
		DocumentSnapshot? current = await ReadCurrentAsync(path, opened, cancellationToken).ConfigureAwait(false);

		if (current is null)
			return Failure($"'{Path.GetFileName(path)}' could not be opened.");

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await _coordinator
			.ReplaceWhenFreeAsync(new DocumentReplaceRequest(current.Identity, content, format ?? current.FileFormat), cancellationToken)
			.ConfigureAwait(false);

		if (replaced.StoreResult is not { Applied: true, Snapshot: { } written })
			return Failure($"'{current.DisplayName}' could not change its text.");

		_histories.NoteText(written.DocumentUri, written.Content);

		return save && _coordinator.GetAttachedViews(written.DocumentUri).Count == 0
			? await SaveAsync(written, cancellationToken).ConfigureAwait(false)
			: null;
	}

	private async Task<DocumentOperationFailure?> SaveAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken)
	{
		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saved = await _coordinator
			.SaveWhenFreeAsync(new DocumentSaveRequest(snapshot.Identity, snapshot.OnDiskStamp), cancellationToken)
			.ConfigureAwait(false);

		return saved.StoreResult is { Outcome: DocumentSaveOutcome.Saved }
			? null
			: saved.StoreResult?.Failure ?? Failure($"'{snapshot.DisplayName}' changed its text but could not write it.");
	}

	private async Task<DocumentOperationFailure?> CreateFileAsync(
		string path,
		string content,
		TextFileFormat? format,
		List<DocumentUri> opened,
		CancellationToken cancellationToken
	)
	{
		DocumentViewCoordinatorOpenResult created = await _coordinator.OpenAsync(path, _creating, cancellationToken).ConfigureAwait(false);

		if (created.Snapshot is not { } snapshot)
			return Failure($"'{Path.GetFileName(path)}' could not be created.");

		if (created.StoreResult is { Outcome: DocumentOpenOutcome.Opened })
			opened.Add(snapshot.DocumentUri);

		// A new document starts empty and clean, so the replacement makes its text a change that the save writes.
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await _coordinator
			.ReplaceWhenFreeAsync(new DocumentReplaceRequest(snapshot.Identity, content, format ?? snapshot.FileFormat), cancellationToken)
			.ConfigureAwait(false);

		if (replaced.StoreResult is not { Applied: true, Snapshot: { } written })
			return Failure($"'{snapshot.DisplayName}' could not take its text.");

		_histories.NoteText(written.DocumentUri, written.Content);

		return await SaveAsync(written, cancellationToken).ConfigureAwait(false);
	}

	private async Task<DocumentOperationFailure?> DeleteFileAsync(string path, List<DocumentUri> opened, CancellationToken cancellationToken)
	{
		DocumentSnapshot? current = await ReadCurrentAsync(path, opened, cancellationToken).ConfigureAwait(false);

		if (current is null)
			return Failure($"'{Path.GetFileName(path)}' could not be opened.");

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await _coordinator
			.DeleteWhenFreeAsync(new DocumentDeleteRequest(current.Identity, current.OnDiskStamp), cancellationToken)
			.ConfigureAwait(false);

		return deleted.StoreResult is { Outcome: DocumentDeleteOutcome.Deleted }
			? null
			: deleted.StoreResult?.Failure ?? Failure($"'{current.DisplayName}' could not be deleted.");
	}

	private async Task<DocumentOperationFailure?> RenameAsync(
		string from,
		string to,
		bool isFolder,
		List<DocumentUri> opened,
		CancellationToken cancellationToken
	)
	{
		if (isFolder)
		{
			DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult> movedFolder = await _coordinator
				.RenameFolderWhenFreeAsync(new DocumentFolderRenameRequest(from, to), cancellationToken)
				.ConfigureAwait(false);

			return movedFolder.StoreResult is { Outcome: DocumentFolderRenameOutcome.Renamed or DocumentFolderRenameOutcome.Unchanged }
				? null
				: movedFolder.StoreResult?.Failure ?? Failure($"The folder '{Path.GetFileName(from)}' could not be moved.");
		}

		DocumentSnapshot? current = await ReadCurrentAsync(from, opened, cancellationToken).ConfigureAwait(false);

		if (current is null)
			return Failure($"'{Path.GetFileName(from)}' could not be opened.");

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> moved = await _coordinator
			.RenameWhenFreeAsync(new DocumentRenameRequest(current.Identity, current.OnDiskStamp, to), cancellationToken)
			.ConfigureAwait(false);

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
				_ = await _coordinator.CloseWhenFreeAsync(new DocumentCloseRequest(current.Identity), CancellationToken.None).ConfigureAwait(false);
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
}
