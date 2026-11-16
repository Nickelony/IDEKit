using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Changes where a tracked document lives: a rename moves its file, and a save-as writes it to another path.
/// </summary>
/// <remarks>
/// A rename and a save-as publish a destination reservation before they start, so an open or a move to the same path
/// waits or reports a busy destination. Each operation releases its reservation before its admission completes.
/// </remarks>
internal sealed class DocumentRelocator
{
	private readonly object _syncRoot;
	private readonly DocumentTracker _tracker;
	private readonly OperationGate _operationGate;
	private readonly AdmittedOperationRunner _runner;
	private readonly IDocumentFileSystem _fileSystem;
	private readonly DocumentIdentityPolicy _identity;
	private readonly StampedFileWorker _io;

	/// <param name="syncRoot">The store's lock, which orders the tracked documents.</param>
	/// <param name="tracker">The tracker of the documents and the reservations.</param>
	/// <param name="operationGate">The gate that releases the reservations an operation published.</param>
	/// <param name="runner">The runner that admits each operation.</param>
	/// <param name="fileSystem">The file system that moves the files and captures their stamps.</param>
	/// <param name="identity">The identity policy of the store, which the file system applies to a move.</param>
	/// <param name="io">The file work that writes a replacement and resolves the stamp a move leaves behind.</param>
	internal DocumentRelocator(
		object syncRoot,
		DocumentTracker tracker,
		OperationGate operationGate,
		AdmittedOperationRunner runner,
		IDocumentFileSystem fileSystem,
		DocumentIdentityPolicy identity,
		StampedFileWorker io
	)
	{
		_syncRoot = syncRoot;
		_tracker = tracker;
		_operationGate = operationGate;
		_runner = runner;
		_fileSystem = fileSystem;
		_identity = identity;
		_io = io;
	}

	/// <summary>Moves a document's file to a destination path and retargets the document onto it.</summary>
	/// <param name="request">The rename request.</param>
	/// <param name="cancellationToken">A token that can cancel the rename.</param>
	/// <returns>The outcome and the snapshot of the document after the rename.</returns>
	/// <exception cref="ArgumentNullException">The request names no document URI.</exception>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal Task<DocumentRenameResult> RenameAsync(DocumentRenameRequest request, CancellationToken cancellationToken)
	{
		// The request identity is validated before the destination path, so the documented ArgumentNullException holds even when
		// the destination cannot be normalized. Begin repeats the check for the shared operation preamble.
		if (request.Identity.DocumentUri is null)
			throw new ArgumentNullException(nameof(request), "The identity of the request names no document URI.");

		if (!DocumentFileConversion.TryCreate(request.DestinationPath, out DocumentUri? destinationUri))
			return Task.FromResult(CreateRenameResult(request, DocumentRenameOutcome.InvalidPath, null));

		DestinationReservation? reservation = null;

		return _runner.RunAsync(
			new AdmittedOperationDescriptor<DocumentRenameResult>
			{
				Identity = request.Identity,
				RequiresFile = true,

				PreGateCheck = document =>
				{
					// The destination normalizes to the document's current path: an exactly repeated spelling is
					// a no-op, while a differently-cased spelling keeps the display-name update path below.
					if (string.Equals(document.DocumentUri.LocalPath, destinationUri.GetFilePath(), StringComparison.Ordinal))
						return OperationPreGateOutcome.NoChange;

					if (
						_tracker.TryGetDocument(destinationUri, out LogicalDocument? destinationDocument)
						&& !ReferenceEquals(destinationDocument, document)
					)
					{
						return OperationPreGateOutcome.DestinationInUse;
					}

					// A destination that is reserved, open, or inside a folder whose rename or recursive
					// delete is in flight cannot receive the move while that operation runs.
					if (_tracker.IsDestinationUnavailable(destinationUri))
						return OperationPreGateOutcome.DestinationBusy;

					return OperationPreGateOutcome.Proceed;
				},

				PostGateSetup = _ => reservation = _tracker.ReserveDestination(destinationUri),

				CreateRefusal = begin =>
				{
					if (begin.PreGateOutcome is { } preGateOutcome)
						return CreateRenameResult(request, DocumentOutcomeConversion.ToRenameOutcome(preGateOutcome), begin.FailureSnapshot);

					return DocumentOutcomeConversion.ToFailureResult(
						begin,
						documentNotFound: DocumentRenameOutcome.DocumentNotFound,
						staleDocumentInstance: DocumentRenameOutcome.StaleDocumentInstance,
						staleDocument: DocumentRenameOutcome.StaleDocument,
						operationInProgress: DocumentRenameOutcome.OperationInProgress,
						factory: (outcome, snapshot) => CreateRenameResult(request, outcome, snapshot)
					);
				},

				ExecuteAsync = (operation, token) => RenameCoreAsync(request, document: operation.Document, destinationUri, cancellationToken: token),

				CreateCanceled = document =>
					CreateRenameResult(request, DocumentRenameOutcome.Canceled, CreateSnapshotUnderLock(_syncRoot, document)),

				CreateFaulted = (document, exception) =>
					CreateRenameResult(
						request,
						outcome: DocumentRenameOutcome.MoveFailed,
						snapshot: CreateSnapshotUnderLock(_syncRoot, document),
						failure: new DocumentOperationFailure(DocumentOperationFailureCodes.MoveFailed, exception.Message, exception)
					),

				Release = _ =>
				{
					if (reservation is not null)
						_operationGate.CompleteDestinationReservation(reservation);
				},
			},

			cancellationToken
		);
	}

	/// <summary>Writes a document's content to a destination path and retargets the document onto it.</summary>
	/// <param name="request">The save-as request.</param>
	/// <param name="cancellationToken">A token that can cancel the save.</param>
	/// <returns>The outcome and the snapshot of the document after the save.</returns>
	/// <exception cref="ArgumentNullException">The request names no document URI.</exception>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal Task<DocumentSaveAsResult> SaveAsAsync(DocumentSaveAsRequest request, CancellationToken cancellationToken)
	{
		// See RenameAsync: the identity is validated before the destination path, so the documented ArgumentNullException holds
		// for every input combination.
		if (request.Identity.DocumentUri is null)
			throw new ArgumentNullException(nameof(request), "The identity of the request names no document URI.");

		if (!DocumentFileConversion.TryCreate(request.DestinationPath, out DocumentUri? destinationUri))
			return Task.FromResult(CreateSaveAsResult(request, DocumentSaveAsOutcome.InvalidPath, null));

		DestinationReservation? reservation = null;
		bool savesInPlace = false;

		return _runner.RunAsync(
			new AdmittedOperationDescriptor<DocumentSaveAsResult>
			{
				Identity = request.Identity,

				PreGateCheck = document =>
				{
					if (_tracker.TryGetDocument(destinationUri, out LogicalDocument? destinationDocument))
					{
						// A destination that resolves to the tracked document itself (including a case variant
						// under a case-insensitive policy) is a save in place: the source file is the destination,
						// so there is no second path and no destination collision.
						if (ReferenceEquals(destinationDocument, document))
						{
							savesInPlace = true;
							return OperationPreGateOutcome.Proceed;
						}

						return OperationPreGateOutcome.DestinationInUse;
					}

					// A destination that is reserved, open, or inside a folder whose rename or recursive
					// delete is in flight cannot receive the save while that operation runs.
					if (_tracker.IsDestinationUnavailable(destinationUri))
						return OperationPreGateOutcome.DestinationBusy;

					return OperationPreGateOutcome.Proceed;
				},

				PostGateSetup = _ =>
				{
					// A save in place writes to the tracked file itself, so no destination identity is reserved
					// and no later open waits behind this operation.
					if (savesInPlace)
						return;

					reservation = _tracker.ReserveDestination(destinationUri);
				},

				CreateRefusal = begin =>
				{
					if (begin.PreGateOutcome is { } preGateOutcome)
						return CreateSaveAsResult(request, DocumentOutcomeConversion.ToSaveAsOutcome(preGateOutcome), begin.FailureSnapshot);

					return DocumentOutcomeConversion.ToFailureResult(
						begin,
						documentNotFound: DocumentSaveAsOutcome.DocumentNotFound,
						staleDocumentInstance: DocumentSaveAsOutcome.StaleDocumentInstance,
						staleDocument: DocumentSaveAsOutcome.StaleDocument,
						operationInProgress: DocumentSaveAsOutcome.OperationInProgress,
						factory: (outcome, snapshot) => CreateSaveAsResult(request, outcome, snapshot)
					);
				},

				ExecuteAsync = (operation, token) =>
					WriteToDestinationAsync(request, operation, destinationUri, savesInPlace, cancellationToken: token),

				CreateCanceled = document =>
					CreateSaveAsResult(request, DocumentSaveAsOutcome.Canceled, CreateSnapshotUnderLock(_syncRoot, document)),

				CreateFaulted = (document, exception) =>
					CreateSaveAsResult(
						request,
						outcome: DocumentSaveAsOutcome.WriteFailed,
						snapshot: CreateSnapshotUnderLock(_syncRoot, document),

						failure: new DocumentOperationFailure(
							DocumentOperationFailureCodes.ClassifyWriteFailure(exception),
							exception.Message,
							exception
						)
					),

				Release = _ =>
				{
					if (reservation is not null)
						_operationGate.CompleteDestinationReservation(reservation);
				},
			},

			cancellationToken
		);
	}

	private async Task<DocumentRenameResult> RenameCoreAsync(
		DocumentRenameRequest request,
		LogicalDocument document,
		DocumentUri destinationUri,
		CancellationToken cancellationToken
	)
	{
		// A rename whose expected source stamp is missing retargets the document identity without a
		// file-system move: there are no bytes to move, and the destination keeps the missing stamp
		// so a later commit creates the file at the new path like any not-yet-written document.
		if (!request.ExpectedOnDiskStamp.Exists)
			return await RenameMissingSourceAsync(request, document, destinationUri, cancellationToken).ConfigureAwait(false);

		ReplacedItem? replaced = null;

		if (request.ReplaceExisting)
		{
			(DocumentRenameResult? refused, replaced) = await SetDestinationAsideAsync(request, document, destinationUri, cancellationToken)
				.ConfigureAwait(false);

			if (refused is not null)
				return refused;
		}

		FileMoveResult move;

		try
		{
			move = await _fileSystem
				.MoveAsync(
					sourcePath: document.DocumentUri.GetFilePath(),
					destinationPath: destinationUri.GetFilePath(),
					expectedSourceStamp: request.ExpectedOnDiskStamp,
					identity: _identity,
					cancellationToken
				)
				.ConfigureAwait(false);
		}
		catch when (replaced is not null)
		{
			// A move that throws and a put-back that fails leave the replaced file aside, which the result has to name.
			DocumentOperationFailure? putBackFailure = await replaced.RestoreAsync().ConfigureAwait(false);

			if (putBackFailure is null)
				throw;

			return CreateRenameResult(
				request,
				outcome: DocumentRenameOutcome.MoveStateUnknown,
				snapshot: CreateSnapshotUnderLock(_syncRoot, document),
				failure: putBackFailure
			);
		}

		if (move.Outcome != FileMoveOutcome.Moved)
		{
			DocumentOperationFailure? asideFailure = replaced is null ? null : await replaced.SettleAfterFailedMoveAsync(move).ConfigureAwait(false);

			return CreateRenameResult(
				request,
				outcome: asideFailure is null ? DocumentOutcomeConversion.ToRenameOutcome(move.Outcome) : DocumentRenameOutcome.MoveStateUnknown,
				snapshot: CreateSnapshotUnderLock(_syncRoot, document),
				observedOnDiskStamp: move.ObservedOnDiskStamp,
				failure: asideFailure ?? move.Failure
			);
		}

		string? leftoverPath = replaced is null ? null : await replaced.DiscardAsync().ConfigureAwait(false);

		FileStamp movedStamp =
			move.ObservedOnDiskStamp
			?? await _io.ResolveMovedStampAsync(destinationUri.GetFilePath(), request.ExpectedOnDiskStamp, cancellationToken).ConfigureAwait(false);

		return CompleteRename(request, document, destinationUri, onDiskStamp: movedStamp, leftoverPath);
	}

	// Sets the file at the destination of a replacing rename aside once the source file proves current, so a stale request replaces
	// nothing. Returns the result that stops the rename, or the aside file that the move has to settle; both are null when nothing
	// stands in the way.
	private async Task<(DocumentRenameResult? Refused, ReplacedItem? Replaced)> SetDestinationAsideAsync(
		DocumentRenameRequest request,
		LogicalDocument document,
		DocumentUri destinationUri,
		CancellationToken cancellationToken
	)
	{
		// A destination that is the source itself under another case is left to the move.
		if (_identity.Comparer.Equals(document.DocumentUri, destinationUri))
			return (null, null);

		FileStamp sourceStamp = await _fileSystem.CaptureStampAsync(document.DocumentUri.GetFilePath(), cancellationToken).ConfigureAwait(false);

		if (sourceStamp != request.ExpectedOnDiskStamp)
		{
			DocumentRenameResult conflict = CreateRenameResult(
				request,
				outcome: DocumentRenameOutcome.ExternalFileConflict,
				snapshot: CreateSnapshotUnderLock(_syncRoot, document),
				observedOnDiskStamp: sourceStamp,

				failure: new DocumentOperationFailure(
					DocumentOperationFailureCodes.ExternalFileConflict,
					"The source file changed before the rename."
				)
			);

			return (conflict, null);
		}

		FileStamp destinationStamp = await _fileSystem.CaptureStampAsync(destinationUri.GetFilePath(), cancellationToken).ConfigureAwait(false);

		// A destination that is no file is left to the move.
		if (!destinationStamp.Exists)
			return (null, null);

		(ReplacedItem? replaced, FileMoveResult? failed) = await ReplacedItem
			.SetFileAsideAsync(
				fileSystem: _fileSystem,
				identity: _identity,
				path: destinationUri.GetFilePath(),
				stamp: destinationStamp,
				cancellationToken
			)
			.ConfigureAwait(false);

		if (failed is null)
			return (null, replaced);

		DocumentRenameResult refused = CreateRenameResult(
			request,

			outcome: failed.Outcome switch
			{
				FileMoveOutcome.ExternalFileConflict or FileMoveOutcome.DestinationExists => DocumentRenameOutcome.DestinationExists,
				FileMoveOutcome.Canceled => DocumentRenameOutcome.Canceled,
				FileMoveOutcome.MoveStateUnknown => DocumentRenameOutcome.MoveStateUnknown,
				_ => DocumentRenameOutcome.MoveFailed,
			},

			snapshot: CreateSnapshotUnderLock(_syncRoot, document),
			observedOnDiskStamp: failed.ObservedOnDiskStamp,
			failure: failed.Failure
		);

		return (refused, null);
	}

	// Retargets a document whose source file does not exist. The source is re-checked: a file or
	// folder that appeared since the caller's snapshot is an ExternalFileConflict (retargeting
	// would strand it under the vacated path), and an occupied destination is a collision, not a target.
	private async Task<DocumentRenameResult> RenameMissingSourceAsync(
		DocumentRenameRequest request,
		LogicalDocument document,
		DocumentUri destinationUri,
		CancellationToken cancellationToken
	)
	{
		FileStamp sourceStamp = await _fileSystem.CaptureStampAsync(document.DocumentUri.GetFilePath(), cancellationToken).ConfigureAwait(false);

		if (sourceStamp.Exists)
		{
			return CreateRenameResult(
				request,
				outcome: DocumentRenameOutcome.ExternalFileConflict,
				snapshot: CreateSnapshotUnderLock(_syncRoot, document),
				observedOnDiskStamp: sourceStamp,

				failure: new DocumentOperationFailure(
					DocumentOperationFailureCodes.ExternalFileConflict,
					"The source file appeared before the rename."
				)
			);
		}

		if (sourceStamp.IsDirectory)
		{
			return CreateRenameResult(
				request,
				outcome: DocumentRenameOutcome.ExternalFileConflict,
				snapshot: CreateSnapshotUnderLock(_syncRoot, document),
				observedOnDiskStamp: sourceStamp,
				failure: new DocumentOperationFailure(DocumentOperationFailureCodes.ExternalFileConflict, "The source path exists as a directory.")
			);
		}

		FileStamp destinationStamp = await _fileSystem.CaptureStampAsync(destinationUri.GetFilePath(), cancellationToken).ConfigureAwait(false);

		if (destinationStamp.Exists || destinationStamp.IsDirectory)
		{
			return CreateRenameResult(
				request,
				outcome: DocumentRenameOutcome.DestinationExists,
				snapshot: CreateSnapshotUnderLock(_syncRoot, document),
				observedOnDiskStamp: destinationStamp
			);
		}

		return CompleteRename(request, document, destinationUri, onDiskStamp: FileStamp.Missing);
	}

	// Updates the tracked identity of a document whose file already reached the destination path. A missing-source retarget
	// arrives here with the missing stamp. The destination reservation, created under the state lock before the operation,
	// excluded tracked documents, destination reservations and in-flight open reservations for the destination, so the identity
	// update cannot orphan the document by failing the dictionary add.
	private DocumentRenameResult CompleteRename(
		DocumentRenameRequest request,
		LogicalDocument document,
		DocumentUri destinationUri,
		FileStamp onDiskStamp,
		string? leftoverPath = null
	)
	{
		lock (_syncRoot)
		{
			_tracker.RemoveDocument(document.DocumentUri);
			document.Retarget(destinationUri, request.DestinationPath, onDiskStamp);
			_tracker.AddDocument(document.DocumentUri, document);

			return CreateRenameResult(
				request,
				outcome: DocumentRenameOutcome.Renamed,
				snapshot: CreateSnapshot(document),
				observedOnDiskStamp: document.OnDiskStamp,
				leftoverPath: leftoverPath
			);
		}
	}

	private async Task<DocumentSaveAsResult> WriteToDestinationAsync(
		DocumentSaveAsRequest request,
		AdmittedOperation operation,
		DocumentUri destinationUri,
		bool savesInPlace,
		CancellationToken cancellationToken
	)
	{
		LogicalDocument document = operation.Document;
		DocumentSnapshot capturedSnapshot = operation.CapturedSnapshot;

		// An untitled document has no source file, so its source stamp is the missing stamp that its snapshot carries.
		FileStamp sourceStamp = document.DocumentUri.LocalPath is { } sourcePath
			? await _fileSystem.CaptureStampAsync(sourcePath, cancellationToken).ConfigureAwait(false)
			: FileStamp.Missing;

		if (sourceStamp != request.ExpectedOnDiskStamp)
		{
			return CreateSaveAsResult(
				request,
				outcome: DocumentSaveAsOutcome.ExternalFileConflict,
				snapshot: CreateSnapshotUnderLock(_syncRoot, document),
				observedOnDiskStamp: sourceStamp,

				failure: new DocumentOperationFailure(
					DocumentOperationFailureCodes.ExternalFileConflict,
					"The source file changed before the save-as."
				)
			);
		}

		// A save in place replaces the source file itself, so the validated source stamp is the
		// replacement's expectation and there is no separate destination to probe. A save to a second
		// path requires the destination to be absent.
		FileStamp replacementExpectation = sourceStamp;

		if (!savesInPlace)
		{
			FileStamp destinationStamp = await _fileSystem.CaptureStampAsync(destinationUri.GetFilePath(), cancellationToken).ConfigureAwait(false);

			if (destinationStamp.Exists)
			{
				return CreateSaveAsResult(
					request,
					outcome: DocumentSaveAsOutcome.DestinationExists,
					snapshot: CreateSnapshotUnderLock(_syncRoot, document),
					observedOnDiskStamp: destinationStamp
				);
			}

			replacementExpectation = FileStamp.Missing;
		}

		(FileReplacementResult? replacement, FileStamp? resolvedStamp, DocumentOperationFailure? stampFailure) = await _io.WriteReplacementAsync(
				filePath: destinationUri.GetFilePath(),
				content: capturedSnapshot.Content,
				fileFormat: capturedSnapshot.FileFormat,
				expectedStamp: replacementExpectation,
				cancellationToken
			)
			.ConfigureAwait(false);

		if (replacement.Outcome != FileReplacementOutcome.Replaced)
		{
			// A conflict from the conditional replacement is a destination conflict for a save to a
			// second path; a save in place re-validated the source file itself, so the same outcome
			// means the tracked file changed again.
			DocumentSaveAsOutcome failureOutcome = replacement.Outcome switch
			{
				FileReplacementOutcome.ExternalFileConflict => savesInPlace
					? DocumentSaveAsOutcome.ExternalFileConflict
					: DocumentSaveAsOutcome.DestinationExists,

				FileReplacementOutcome.DestinationExists => DocumentSaveAsOutcome.DestinationExists,
				FileReplacementOutcome.Canceled => DocumentSaveAsOutcome.Canceled,
				FileReplacementOutcome.ReplacementStateUnknown => DocumentSaveAsOutcome.ReplacementStateUnknown,
				_ => DocumentSaveAsOutcome.WriteFailed,
			};

			return CreateSaveAsResult(
				request,
				outcome: failureOutcome,
				snapshot: CreateSnapshotUnderLock(_syncRoot, document),
				observedOnDiskStamp: replacement.ObservedOnDiskStamp,
				failure: replacement.Failure
			);
		}

		if (resolvedStamp is null)
		{
			return CreateSaveAsResult(
				request,
				outcome: DocumentSaveAsOutcome.ReplacementStateUnknown,
				snapshot: CreateSnapshotUnderLock(_syncRoot, document),
				failure: stampFailure
			);
		}

		return CommitSavedAs(request, document, capturedSnapshot, destinationUri, resolvedStamp: resolvedStamp.Value);
	}

	// Retargets the document onto its save-as destination and records the written baseline under the state lock, because the
	// write that precedes it ran outside the lock.
	private DocumentSaveAsResult CommitSavedAs(
		DocumentSaveAsRequest request,
		LogicalDocument document,
		DocumentSnapshot capturedSnapshot,
		DocumentUri destinationUri,
		FileStamp resolvedStamp
	)
	{
		lock (_syncRoot)
		{
			// For a save to a second path, the destination reservation and the pre-gate destination checks prove the destination is
			// unoccupied for the whole operation, so the identity update cannot orphan the document by failing the dictionary add.
			// A save in place reuses the tracked URI.
			_tracker.RemoveDocument(document.DocumentUri);
			document.Retarget(destinationUri, request.DestinationPath, resolvedStamp);

			document.InstallBaseline(
				content: capturedSnapshot.Content,
				fileFormat: capturedSnapshot.FileFormat,
				version: capturedSnapshot.Version,
				onDiskStamp: resolvedStamp
			);

			_tracker.AddDocument(document.DocumentUri, document);

			return CreateSaveAsResult(
				request,
				outcome: DocumentSaveAsOutcome.SavedAs,
				snapshot: CreateSnapshot(document),
				observedOnDiskStamp: document.OnDiskStamp
			);
		}
	}
}
