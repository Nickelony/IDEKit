using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Editing;

/// <summary>
/// Carries out the file operations of a language-server edit through a view coordinator, so the store and its views
/// follow each one.
/// </summary>
/// <remarks>
/// <para>
/// The store changes files only through documents, so an operation opens its file first. A file that the store
/// cannot load as text therefore fails its operation, and a folder is told from a file by the failed open.
/// </para>
/// <list type="bullet">
/// <item><description>A create writes the new document.</description></item>
/// <item><description>A rename moves the document and rebases the identity its views hold.</description></item>
/// <item><description>A delete removes the document and closes its views.</description></item>
/// <item><description>A folder rename or delete moves every tracked document below it with it.</description></item>
/// </list>
/// <para>
/// A document that the operation opened because the store did not track it is closed when the operation ends
/// and the document is clean and unviewed, because the file already holds its text. Each operation reports how it ended
/// and never throws for a refusal; a canceled token ends the operation as a failure with the canceled code.
/// </para>
/// </remarks>
internal sealed class ResourceOperationRunner
{
	private readonly IDocumentViewCoordinator _coordinator;

	private readonly DocumentOpenOptions _existingOnly;
	private readonly DocumentOpenOptions _creating;

	// The documents the running operation opened because the store did not track them, which the runner runs one operation at a time.
	private readonly List<DocumentKey> _opened = [];

	/// <param name="coordinator">The coordinator whose store holds the documents and whose views follow them.</param>
	/// <param name="openOptions">
	/// The encoding and new-file format defaults for the files the runner opens,
	/// or <see langword="null"/> for the defaults.
	/// </param>
	internal ResourceOperationRunner(IDocumentViewCoordinator coordinator, DocumentOpenOptions? openOptions)
	{
		DocumentOpenOptions options = openOptions ?? DocumentOpenOptions.Default;

		_coordinator = coordinator;
		_existingOnly = options with { CreateIfMissing = false };
		_creating = options with { CreateIfMissing = true };
	}

	/// <summary>Carries out an operation.</summary>
	/// <param name="operation">The operation to carry out.</param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <returns>How the operation ended.</returns>
	internal async Task<ResourceOperationResult> RunAsync(ResourceOperation operation, CancellationToken cancellationToken)
	{
		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			return operation switch
			{
				CreateFile create => await CreateAsync(create, cancellationToken).ConfigureAwait(false),
				RenameFile rename => await RenameAsync(rename, cancellationToken).ConfigureAwait(false),
				DeleteFile delete => await DeleteAsync(delete, cancellationToken).ConfigureAwait(false),
				_ => throw new ArgumentException("The operation is not a case of the closed hierarchy.", nameof(operation)),
			};
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return Failed(operation, DocumentOperationFailureCodes.Canceled, "The file operation was canceled.");
		}
		finally
		{
			await CloseOpenedAsync().ConfigureAwait(false);
		}
	}

	// A file operation leaves its files written or moved, so a document it opened holds nothing the store must keep. Left
	// tracked, the document would answer a later open of the file with its old text, and the host would never learn it was
	// opened, because no result lists it. The document of a rename is found by its key, which the rename keeps.
	private async Task CloseOpenedAsync()
	{
		if (_opened.Count == 0)
			return;

		DocumentKey[] opened = [.. _opened];

		_opened.Clear();

		foreach (DocumentKey documentKey in opened)
		{
			DocumentSnapshot? current = _coordinator.Documents.GetSnapshots().FirstOrDefault(snapshot => snapshot.DocumentKey == documentKey);

			if (current is { IsDirty: false } && _coordinator.GetAttachedViews(current.DocumentUri).Count == 0)
				_ = await _coordinator.CloseWhenFreeAsync(current, CancellationToken.None).ConfigureAwait(false);
		}
	}

	private async Task<ResourceOperationResult> CreateAsync(CreateFile create, CancellationToken cancellationToken)
	{
		if (create.DocumentUri.LocalPath is not { } path)
			return NotLocal(create, create.DocumentUri);

		Probe probe = await ProbeAsync(path, cancellationToken).ConfigureAwait(false);

		if (probe.Snapshot is { } existing)
		{
			if (create.Overwrite)
				return await WriteEmptyAsync(create, existing, cancellationToken).ConfigureAwait(false);

			return create.IgnoreIfExists
				? new ResourceOperationResult(create, ResourceOperationOutcome.Ignored)
				: Failed(create, DocumentViewOperationFailureCodes.ResourceExists, $"'{path}' exists.");
		}

		if (probe.Kind == ProbeKind.Folder)
			return Failed(create, DocumentViewOperationFailureCodes.ResourceIsFolder, $"'{path}' is a folder, so it cannot be created as a file.");

		if (probe.Kind == ProbeKind.Unreadable)
			return Failed(create, probe.FailureOrUnknown(path));

		if (EnsureFolderAbove(path) is { } notCreated)
			return Failed(create, notCreated);

		DocumentViewCoordinatorOpenResult opened = await _coordinator.OpenAsync(path, _creating, cancellationToken).ConfigureAwait(false);

		RememberOpened(opened);

		return
			opened is { Succeeded: true, Snapshot: { } created }
			? await WriteEmptyAsync(create, created, cancellationToken).ConfigureAwait(false)
			: Failed(create, opened.Failure ?? new DocumentOperationFailure(opened.Outcome.ToString(), $"'{path}' could not be created."));
	}

	// The document starts empty and clean, so a save with nothing to write would leave a new file unwritten; the replace makes the empty text a
	// change the save persists, and an existing file is emptied the same way.
	private async Task<ResourceOperationResult> WriteEmptyAsync(CreateFile create, DocumentSnapshot snapshot, CancellationToken cancellationToken)
	{
		DocumentSnapshot current = snapshot;

		if (current.Content.Length > 0)
		{
			DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await _coordinator
				.ReplaceWhenFreeAsync(new DocumentReplaceRequest(current.Identity, string.Empty, current.FileFormat), cancellationToken)
				.ConfigureAwait(false);

			if (replaced.StoreResult is not { Applied: true, Snapshot: { } emptied })
				return Refused(create, replaced, "emptied");

			current = emptied;
		}

		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saved = await _coordinator
			.SaveWhenFreeAsync(new DocumentSaveRequest(current.Identity, current.OnDiskStamp), cancellationToken)
			.ConfigureAwait(false);

		return saved.StoreResult is { Outcome: DocumentSaveOutcome.Saved } && saved.StoreResult.Snapshot is { ExistsOnDisk: true }
				? new ResourceOperationResult(create, ResourceOperationOutcome.Applied) { Previous = snapshot }
			: saved.StoreResult is { } rejected
				? Failed(
					create,
					rejected.Failure ?? new DocumentOperationFailure(rejected.Outcome.ToString(), $"'{current.DisplayName}' was not written.")
				)
			: Refused(create, saved, "written");
	}

	private async Task<ResourceOperationResult> RenameAsync(RenameFile rename, CancellationToken cancellationToken)
	{
		if (rename.OldDocumentUri.LocalPath is not { } sourcePath)
			return NotLocal(rename, rename.OldDocumentUri);

		if (rename.NewDocumentUri.LocalPath is not { } destinationPath)
			return NotLocal(rename, rename.NewDocumentUri);

		Probe source = await ProbeAsync(sourcePath, cancellationToken).ConfigureAwait(false);

		if (source.Snapshot is not { } snapshot)
		{
			return source.Kind switch
			{
				ProbeKind.Missing => Failed(rename, DocumentViewOperationFailureCodes.ResourceNotFound, $"'{sourcePath}' does not exist."),
				ProbeKind.Folder => await RenameFolderAsync(rename, sourcePath, destinationPath, cancellationToken).ConfigureAwait(false),
				_ => Failed(rename, source.FailureOrUnknown(sourcePath)),
			};
		}

		if (EnsureFolderAbove(destinationPath) is { } notCreated)
			return Failed(rename, notCreated);

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> moved = await MoveAsync(snapshot, destinationPath, cancellationToken)
			.ConfigureAwait(false);

		DocumentSnapshot? replaced = null;

		if (moved.StoreResult.Outcome is DocumentRenameOutcome.DestinationExists or DocumentRenameOutcome.DestinationTracked)
		{
			if (!rename.Overwrite)
			{
				return rename.IgnoreIfExists
					? new ResourceOperationResult(rename, ResourceOperationOutcome.Ignored)
					: Failed(rename, DocumentViewOperationFailureCodes.ResourceExists, $"'{destinationPath}' exists.");
			}

			(replaced, ResourceOperationResult? refused) = await DeleteDestinationAsync(rename, destinationPath, cancellationToken).ConfigureAwait(false);

			if (refused is not null)
				return refused;

			moved = await MoveAsync(snapshot, destinationPath, cancellationToken).ConfigureAwait(false);
		}

		DocumentRenameResult result = moved.StoreResult;

		return result.Succeeded
			? new ResourceOperationResult(rename, ResourceOperationOutcome.Applied) { Previous = replaced }
			: Failed(rename, result.Failure ?? new DocumentOperationFailure(result.Outcome.ToString(), $"'{sourcePath}' was not renamed.")) with
			{
				Previous = replaced,
			};
	}

	private Task<DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>> MoveAsync(
		DocumentSnapshot snapshot,
		string destinationPath,
		CancellationToken cancellationToken
	)
	{
		return _coordinator.RenameWhenFreeAsync(new DocumentRenameRequest(snapshot.Identity, snapshot.OnDiskStamp, destinationPath), cancellationToken);
	}

	// A rename that overwrites replaces a file and never a folder. The destination is opened to delete it, so the delete reaches its views too.
	private async Task<(DocumentSnapshot? Replaced, ResourceOperationResult? Refused)> DeleteDestinationAsync(
		RenameFile rename,
		string destinationPath,
		CancellationToken cancellationToken
	)
	{
		Probe destination = await ProbeAsync(destinationPath, cancellationToken).ConfigureAwait(false);

		if (destination.Snapshot is not { } existing)
		{
			ResourceOperationResult? refused = destination.Kind switch
			{
				ProbeKind.Missing => null,

				ProbeKind.Folder => Failed(
					rename,
					DocumentViewOperationFailureCodes.ResourceIsFolder,
					$"'{destinationPath}' is a folder, which a rename does not overwrite."
				),

				_ => Failed(rename, destination.FailureOrUnknown(destinationPath)),
			};

			return (null, refused);
		}

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await _coordinator
			.DeleteWhenFreeAsync(new DocumentDeleteRequest(existing.Identity, existing.OnDiskStamp), cancellationToken)
			.ConfigureAwait(false);

		return deleted.StoreResult is { Outcome: DocumentDeleteOutcome.Deleted } ? (existing, null)
			: deleted.StoreResult is { } failed
				? (
					null,
					Failed(rename, failed.Failure ?? new DocumentOperationFailure(failed.Outcome.ToString(), $"'{destinationPath}' was not replaced."))
				)
			: (null, Refused(rename, deleted, "replaced"));
	}

	private async Task<ResourceOperationResult> RenameFolderAsync(
		RenameFile rename,
		string sourcePath,
		string destinationPath,
		CancellationToken cancellationToken
	)
	{
		if (EnsureFolderAbove(destinationPath) is { } notCreated)
			return Failed(rename, notCreated);

		DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult> moved = await _coordinator
			.RenameFolderWhenFreeAsync(new DocumentFolderRenameRequest(sourcePath, destinationPath), cancellationToken)
			.ConfigureAwait(false);

		if (moved.StoreResult is not { } result)
			return Failed(rename, DocumentViewOperationFailureCodes.ViewHoldsPendingEdits, $"A view below '{sourcePath}' blocked the rename.");

		return result.Outcome switch
		{
			DocumentFolderRenameOutcome.Renamed or DocumentFolderRenameOutcome.Unchanged => new ResourceOperationResult(
				rename,
				ResourceOperationOutcome.Applied
			),

			DocumentFolderRenameOutcome.DestinationExists
			or DocumentFolderRenameOutcome.DestinationTracked when rename.IgnoreIfExists && !rename.Overwrite => new ResourceOperationResult(
				rename,
				ResourceOperationOutcome.Ignored
			),

			DocumentFolderRenameOutcome.DestinationExists or DocumentFolderRenameOutcome.DestinationTracked => Failed(
				rename,
				DocumentViewOperationFailureCodes.ResourceExists,
				$"'{destinationPath}' exists, and a folder rename does not overwrite."
			),

			_ => Failed(rename, result.Failure ?? new DocumentOperationFailure(result.Outcome.ToString(), $"'{sourcePath}' was not renamed.")),
		};
	}

	private async Task<ResourceOperationResult> DeleteAsync(DeleteFile delete, CancellationToken cancellationToken)
	{
		if (delete.DocumentUri.LocalPath is not { } path)
			return NotLocal(delete, delete.DocumentUri);

		Probe probe = await ProbeAsync(path, cancellationToken).ConfigureAwait(false);

		if (probe.Snapshot is not { } snapshot)
		{
			return probe.Kind switch
			{
				ProbeKind.Missing => delete.IgnoreIfNotExists
					? new ResourceOperationResult(delete, ResourceOperationOutcome.Ignored)
					: Failed(delete, DocumentViewOperationFailureCodes.ResourceNotFound, $"'{path}' does not exist."),

				ProbeKind.Folder => await DeleteFolderAsync(delete, path, cancellationToken).ConfigureAwait(false),
				_ => Failed(delete, probe.FailureOrUnknown(path)),
			};
		}

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await _coordinator
			.DeleteWhenFreeAsync(new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp), cancellationToken)
			.ConfigureAwait(false);

		return deleted.StoreResult is { Outcome: DocumentDeleteOutcome.Deleted }
				? new ResourceOperationResult(delete, ResourceOperationOutcome.Applied) { Previous = snapshot }
			: deleted.StoreResult is { } failed
				? Failed(delete, failed.Failure ?? new DocumentOperationFailure(failed.Outcome.ToString(), $"'{path}' was not deleted."))
			: Refused(delete, deleted, "deleted");
	}

	private async Task<ResourceOperationResult> DeleteFolderAsync(DeleteFile delete, string path, CancellationToken cancellationToken)
	{
		if (!delete.Recursive)
			return Failed(delete, DocumentViewOperationFailureCodes.ResourceIsFolder, $"'{path}' is a folder, and the delete is not recursive.");

		DocumentFolderDeleteRequest request = new(path)
		{
			ExpectedDocuments = [.. _coordinator.Documents.GetSnapshotsUnderFolder(path).Select(document => document.Identity)],
		};

		DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult> deleted = await _coordinator
			.DeleteFolderWhenFreeAsync(request, cancellationToken)
			.ConfigureAwait(false);

		if (deleted.StoreResult is not { } result)
			return Failed(delete, DocumentViewOperationFailureCodes.ViewHoldsPendingEdits, $"A view below '{path}' blocked the delete.");

		return result.Succeeded
			? new ResourceOperationResult(delete, ResourceOperationOutcome.Applied)
			: Failed(delete, result.Failure ?? new DocumentOperationFailure(result.Outcome.ToString(), $"'{path}' was not deleted."));
	}

	private async Task<Probe> ProbeAsync(string path, CancellationToken cancellationToken)
	{
		DocumentViewCoordinatorOpenResult open = await _coordinator.OpenAsync(path, _existingOnly, cancellationToken).ConfigureAwait(false);

		RememberOpened(open);

		return open switch
		{
			{ Succeeded: true, Snapshot: { } snapshot } => new Probe(ProbeKind.File, snapshot, Failure: null),

			{ Outcome: DocumentViewCoordinatorOpenOutcome.NotFound } => new Probe(ProbeKind.Missing, Snapshot: null, Failure: null),
			{ Outcome: DocumentViewCoordinatorOpenOutcome.IsDirectory } => new Probe(ProbeKind.Folder, Snapshot: null, Failure: null),

			_ => new Probe(
				ProbeKind.Unreadable,
				Snapshot: null,
				open.Failure ?? new DocumentOperationFailure(open.Outcome.ToString(), $"'{path}' could not be opened.")
			),
		};
	}

	private void RememberOpened(DocumentViewCoordinatorOpenResult open)
	{
		if (open is { Snapshot: { } snapshot, StoreResult.Outcome: DocumentOpenOutcome.Opened })
			_opened.Add(snapshot.DocumentKey);
	}

	// The store moves and writes files but never makes the folders above them, which a language server takes for granted when it moves a file into
	// a new folder or creates one there. The folders are made with the local file system, because the targets are local paths.
	private static DocumentOperationFailure? EnsureFolderAbove(string path)
	{
		try
		{
			if (Path.GetDirectoryName(path) is { Length: > 0 } folder)
				Directory.CreateDirectory(folder);

			return null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
		{
			return DocumentOperationFailure.FromException(exception, DocumentOperationFailureCodes.CreateDirectoryFailed);
		}
	}

	private static ResourceOperationResult NotLocal(ResourceOperation operation, DocumentUri documentUri) =>
		Failed(operation, DocumentViewOperationFailureCodes.ResourceNotLocal, $"'{documentUri}' is no local file or folder.");

	// A view of the document held edits the store does not have, so the store was not reached.
	private static ResourceOperationResult Refused<T>(ResourceOperation operation, DocumentViewCoordinatorResult<T> blocked, string verb)
		where T : class
	{
		string viewIds = string.Join(", ", blocked.ViewSynchronization.Issues.Select(static issue => issue.ViewId));

		return Failed(
			operation,
			DocumentViewOperationFailureCodes.ViewHoldsPendingEdits,
			$"The views {viewIds} hold edits the store does not have, so the file was not {verb}."
		);
	}

	private static ResourceOperationResult Failed(ResourceOperation operation, string code, string message) =>
		Failed(operation, new DocumentOperationFailure(code, message));

	private static ResourceOperationResult Failed(ResourceOperation operation, DocumentOperationFailure failure) =>
		new(operation, ResourceOperationOutcome.Failed, failure);

	private enum ProbeKind
	{
		Missing,
		File,
		Folder,
		Unreadable,
	}

	private readonly record struct Probe(ProbeKind Kind, DocumentSnapshot? Snapshot, DocumentOperationFailure? Failure)
	{
		internal DocumentOperationFailure FailureOrUnknown(string path) =>
			Failure ?? new DocumentOperationFailure(Kind.ToString(), $"'{path}' could not be opened.");
	}
}
