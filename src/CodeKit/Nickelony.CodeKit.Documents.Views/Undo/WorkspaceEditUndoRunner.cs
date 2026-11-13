using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Undo;

// Takes back the changes of one step, newest first, after it checked that every file is as the step left it.
internal sealed class WorkspaceEditUndoRunner
{
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly DocumentOpenOptions _existingOnly;
	private readonly LocalPathComparisonPolicy _comparison;
	private readonly List<DocumentUri> _opened = [];

	internal WorkspaceEditUndoRunner(IDocumentViewCoordinator coordinator, DocumentOpenOptions? openOptions)
	{
		_coordinator = coordinator;
		_existingOnly = (openOptions ?? DocumentOpenOptions.Default) with { CreateIfMissing = false };
		_comparison = coordinator.Documents.Options.DocumentIdentity.FileDefault;
	}

	// The documents that the check or the undo opened because the store did not track them.
	internal IReadOnlyList<DocumentUri> OpenedDocuments => _opened;

	// Returns why the step cannot be taken back now, or null when every file is as the step left it. Nothing changes.
	internal async Task<string?> FindRefusalAsync(IReadOnlyList<WorkspaceEditAction> actions, CancellationToken cancellationToken)
	{
		if (actions.OfType<UnrestorableChange>().FirstOrDefault() is { } unrestorable)
			return unrestorable.Reason;

		Dictionary<string, string> expectedText = new(_comparison.Comparer);

		List<string> expectedPresent = [];
		List<string> expectedAbsent = [];

		for (int index = 0; index < actions.Count; index++)
		{
			switch (actions[index])
			{
				case TextChangeAction text:
					expectedText[FinalPath(text.FilePath, actions, index)] = text.AfterContent;
					break;

				case FileCreationAction created:
					expectedText.TryAdd(FinalPath(created.FilePath, actions, index), string.Empty);
					break;

				case FileRenameAction renamed:
					expectedPresent.Add(FinalPath(renamed.NewPath, actions, index));
					expectedAbsent.Add(FinalPath(renamed.OldPath, actions, index));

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

			DocumentSnapshot? current = await ReadCurrentAsync(path, cancellationToken).ConfigureAwait(false);

			if (current is null)
				return $"'{Path.GetFileName(path)}' was renamed or deleted after the edit.";

			if (current.Content != expected)
				return $"'{Path.GetFileName(path)}' changed after the edit.";
		}

		return null;
	}

	// Takes the changes back, newest first, and returns the failure of the first one that did not apply, or null when all did.
	internal async Task<DocumentOperationFailure?> UndoAsync(IReadOnlyList<WorkspaceEditAction> actions, CancellationToken cancellationToken)
	{
		for (int index = actions.Count - 1; index >= 0; index--)
		{
			cancellationToken.ThrowIfCancellationRequested();

			DocumentOperationFailure? failure = actions[index] switch
			{
				TextChangeAction text => await RestoreTextAsync(text, cancellationToken).ConfigureAwait(false),
				FileCreationAction created => await DeleteCreatedAsync(created, cancellationToken).ConfigureAwait(false),
				FileRenameAction renamed => await RenameBackAsync(renamed, cancellationToken).ConfigureAwait(false),
				_ => null,
			};

			if (failure is not null)
				return failure;
		}

		return null;
	}

	private async Task<DocumentOperationFailure?> RestoreTextAsync(TextChangeAction text, CancellationToken cancellationToken)
	{
		DocumentSnapshot? current = await ReadCurrentAsync(text.FilePath, cancellationToken).ConfigureAwait(false);

		if (current is null)
			return Failure($"'{Path.GetFileName(text.FilePath)}' could not be opened.");

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await _coordinator
			.ReplaceAsync(new DocumentReplaceRequest(current.Identity, text.BeforeContent, text.BeforeFormat ?? current.FileFormat), cancellationToken)
			.ConfigureAwait(false);

		if (replaced.StoreResult is not { Applied: true, Snapshot: { } restored })
			return Failure($"'{current.DisplayName}' could not take back its text.");

		if (!text.WasCommitted || _coordinator.GetAttachedViews(restored.DocumentUri).Count > 0)
			return null;

		DocumentViewCoordinatorDocumentResult<DocumentCommitResult> committed = await _coordinator
			.CommitAsync(new DocumentCommitRequest(restored.Identity, restored.OnDiskStamp), cancellationToken)
			.ConfigureAwait(false);

		return committed.StoreResult is { Outcome: DocumentCommitOutcome.Committed }
			? null
			: committed.StoreResult?.Failure ?? Failure($"'{restored.DisplayName}' took back its text but could not write it.");
	}

	private async Task<DocumentOperationFailure?> DeleteCreatedAsync(FileCreationAction created, CancellationToken cancellationToken)
	{
		DocumentSnapshot? current = await ReadCurrentAsync(created.FilePath, cancellationToken).ConfigureAwait(false);

		if (current is null)
			return Failure($"'{Path.GetFileName(created.FilePath)}' could not be opened.");

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await _coordinator
			.DeleteAsync(new DocumentDeleteRequest(current.Identity, current.OnDiskStamp), cancellationToken)
			.ConfigureAwait(false);

		return deleted.StoreResult is { Outcome: DocumentDeleteOutcome.Deleted }
			? null
			: deleted.StoreResult?.Failure ?? Failure($"'{current.DisplayName}' could not be deleted.");
	}

	private async Task<DocumentOperationFailure?> RenameBackAsync(FileRenameAction renamed, CancellationToken cancellationToken)
	{
		if (renamed.IsFolder)
		{
			DocumentViewCoordinatorDirectoryResult<DocumentDirectoryRenameResult> movedFolder = await _coordinator
				.RenameDirectoryAsync(new DocumentDirectoryRenameRequest(renamed.NewPath, renamed.OldPath), cancellationToken)
				.ConfigureAwait(false);

			return movedFolder.StoreResult is { Outcome: DocumentDirectoryRenameOutcome.Renamed or DocumentDirectoryRenameOutcome.NoChange }
				? null
				: movedFolder.StoreResult?.Failure ?? Failure($"The folder '{Path.GetFileName(renamed.NewPath)}' could not be moved back.");
		}

		DocumentSnapshot? current = await ReadCurrentAsync(renamed.NewPath, cancellationToken).ConfigureAwait(false);

		if (current is null)
			return Failure($"'{Path.GetFileName(renamed.NewPath)}' could not be opened.");

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> moved = await _coordinator
			.RenameAsync(new DocumentRenameRequest(current.Identity, current.OnDiskStamp, renamed.OldPath), cancellationToken)
			.ConfigureAwait(false);

		return moved.StoreResult.Outcome is DocumentRenameOutcome.Renamed or DocumentRenameOutcome.NoChange
			? null
			: moved.StoreResult.Failure ?? Failure($"'{current.DisplayName}' could not be moved back.");
	}

	// The snapshot of a file as it is now: the tracked document after its views published, or the file opened from disk. A file that is gone gives null.
	private async Task<DocumentSnapshot?> ReadCurrentAsync(string path, CancellationToken cancellationToken)
	{
		DocumentUri documentUri = DocumentUri.FromLocalPath(path);

		if (!_coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? tracked))
		{
			DocumentViewCoordinatorOpenResult opened = await _coordinator.OpenAsync(path, _existingOnly, cancellationToken).ConfigureAwait(false);

			if (opened.Snapshot is not { } snapshot)
				return null;

			if (opened.StoreResult is { Outcome: DocumentOpenOutcome.Opened })
				_opened.Add(documentUri);

			tracked = snapshot;
		}

		DocumentViewCoordinatorPublicationResult published = await _coordinator
			.PublishPendingEditsAsync(documentUri, cancellationToken)
			.ConfigureAwait(false);

		return published.ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Synchronized ? published.Snapshot ?? tracked : null;
	}

	// Follows a path through the renames that came after the change, so the check reads the file where it lives now.
	private string FinalPath(string filePath, IReadOnlyList<WorkspaceEditAction> actions, int afterIndex)
	{
		string path = filePath;

		for (int index = afterIndex + 1; index < actions.Count; index++)
		{
			if (actions[index] is not FileRenameAction renamed)
				continue;

			if (renamed.IsFolder)
			{
				if (LocalPath.IsDirectoryOrDescendant(path, renamed.OldPath, _comparison))
					path = LocalPath.Rebase(normalizedPath: path, normalizedSourceDirectory: renamed.OldPath, destinationDirectory: renamed.NewPath, comparison: _comparison);
			}
			else if (_comparison.Comparer.Equals(path, renamed.OldPath))
			{
				path = renamed.NewPath;
			}
		}

		return path;
	}

	private static DocumentOperationFailure Failure(string message) => new(DocumentViewOperationFailureCodes.UndoFailed, message);
}
