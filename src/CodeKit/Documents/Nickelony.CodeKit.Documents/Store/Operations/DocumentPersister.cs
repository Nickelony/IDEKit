using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;
using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Writes a tracked document's logical content to its file and resolves an external conflict between the two.
/// </summary>
/// <remarks>
/// Every operation runs through the <see cref="AdmittedOperationRunner"/>, so a document has at most one file
/// operation in flight. Reads and writes run outside the store lock, and the tracked document changes only under it.
/// </remarks>
internal sealed class DocumentPersister
{
	private readonly object _syncRoot;
	private readonly AdmittedOperationRunner _runner;
	private readonly StampedFileWorker _io;

	/// <param name="syncRoot">The store's lock, which orders the tracked documents.</param>
	/// <param name="runner">The runner that admits each operation.</param>
	/// <param name="io">The file work that reads and writes a document's file.</param>
	internal DocumentPersister(object syncRoot, AdmittedOperationRunner runner, StampedFileWorker io)
	{
		_syncRoot = syncRoot;
		_runner = runner;
		_io = io;
	}

	/// <summary>Writes a document's logical content to its file.</summary>
	/// <param name="request">The commit request.</param>
	/// <param name="forceWrite">
	/// Whether to write even when the document is clean and its file exists, as a conflict resolved in favor
	/// of the logical content does.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the commit.</param>
	/// <returns>The outcome and the snapshot of the document after the commit.</returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal Task<DocumentCommitResult> CommitAsync(DocumentCommitRequest request, bool forceWrite, CancellationToken cancellationToken)
	{
		return _runner.RunAsync(
			new AdmittedOperationDescriptor<DocumentCommitResult>
			{
				Identity = request.Identity,
				RequiresFile = true,

				CreateRefusal = begin =>
					DocumentOutcomeConversion.ToFailureResult(
						begin,
						documentNotFound: DocumentCommitOutcome.DocumentNotFound,
						staleDocumentInstance: DocumentCommitOutcome.StaleDocumentInstance,
						staleDocument: DocumentCommitOutcome.StaleDocument,
						notOnDisk: DocumentCommitOutcome.NotOnDisk,
						operationInProgress: DocumentCommitOutcome.OperationInProgress,
						factory: (outcome, snapshot) => CreateCommitResult(request, outcome, snapshot)
					),

				ExecuteAsync = (operation, token) => WriteAsync(request, forceWrite, operation, cancellationToken: token),

				CreateCanceled = document =>
				{
					lock (_syncRoot)
						return CreateCommitResult(request, DocumentCommitOutcome.Canceled, CreateSnapshot(document));
				},

				CreateFaulted = (document, exception) =>
				{
					lock (_syncRoot)
					{
						return CreateCommitResult(
							request,
							outcome: DocumentCommitOutcome.WriteFailed,
							snapshot: CreateSnapshot(document),

							failure: new DocumentOperationFailure(
								DocumentOperationFailureCodes.ClassifyWriteFailure(exception),
								exception.Message,
								exception
							)
						);
					}
				},
			},

			cancellationToken
		);
	}

	/// <summary>Resolves an external conflict in favor of the logical content or of the disk.</summary>
	/// <param name="request">The resolution request.</param>
	/// <param name="cancellationToken">A token that can cancel the resolution.</param>
	/// <returns>The outcome and the snapshot of the document after the resolution.</returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The request names a choice that is not defined.</exception>
	internal async Task<DocumentConflictResolutionResult> ResolveExternalConflictAsync(
		DocumentConflictResolutionRequest request,
		CancellationToken cancellationToken
	)
	{
		// An undefined choice must not silently take the ResolveWithDisk branch, which would discard the
		// caller's unsaved logical content without an explicit decision.
		if (request.Mode is not (DocumentConflictResolutionMode.ResolveWithLogical or DocumentConflictResolutionMode.ResolveWithDisk))
			throw new ArgumentOutOfRangeException(nameof(request), request.Mode, "The conflict resolution mode is not a defined value.");

		if (request.Mode == DocumentConflictResolutionMode.ResolveWithLogical)
			return await ResolveWithLogicalAsync(request, cancellationToken).ConfigureAwait(false);

		return await _runner
			.RunAsync(
				new AdmittedOperationDescriptor<DocumentConflictResolutionResult>
				{
					Identity = request.Identity,
					RequiresFile = true,
					Cancellation = AdmittedOperationCancellationMode.Caller,

					CreateRefusal = begin =>
						DocumentOutcomeConversion.ToFailureResult(
							begin,
							documentNotFound: DocumentConflictResolutionOutcome.DocumentNotFound,
							staleDocumentInstance: DocumentConflictResolutionOutcome.StaleDocumentInstance,
							staleDocument: DocumentConflictResolutionOutcome.StaleDocument,
							notOnDisk: DocumentConflictResolutionOutcome.NotOnDisk,
							operationInProgress: DocumentConflictResolutionOutcome.OperationInProgress,
							factory: (outcome, snapshot) => CreateConflictResolutionResult(request, outcome, snapshot)
						),

					ExecuteAsync = (operation, token) => AdoptDiskAsync(request, operation, token),
				},

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private async Task<DocumentCommitResult> WriteAsync(
		DocumentCommitRequest request,
		bool forceWrite,
		AdmittedOperation operation,
		CancellationToken cancellationToken
	)
	{
		LogicalDocument document = operation.Document;
		DocumentSnapshot capturedSnapshot = operation.CapturedSnapshot;

		// The conditional replacement validates the caller's expected stamp against its own capture,
		// so an accepted commit that writes reads and hashes the file once. A clean tracked document
		// whose file exists is a no-op, validated against the tracked stamp rather than a fresh capture.
		if (!forceWrite && !capturedSnapshot.IsDirty && capturedSnapshot.ExistsOnDisk)
			return ResolveCleanCommitNoOp(request, document, capturedSnapshot);

		(FileReplacementResult? replacement, FileStamp? resolvedStamp, DocumentOperationFailure? stampFailure) = await _io.WriteReplacementAsync(
				filePath: capturedSnapshot.DocumentUri.GetFilePath(),
				content: capturedSnapshot.Content,
				fileFormat: capturedSnapshot.FileFormat,
				expectedStamp: request.ExpectedOnDiskStamp,
				cancellationToken
			)
			.ConfigureAwait(false);

		if (replacement.Outcome == FileReplacementOutcome.Replaced)
		{
			if (resolvedStamp is null)
			{
				return CreateCurrentCommitResult(
					request,
					document,
					outcome: DocumentCommitOutcome.ReplacementStateUnknown,
					observedOnDiskStamp: null,
					failure: stampFailure
				);
			}

			return InstallCommittedBaseline(request, document, capturedSnapshot, onDiskStamp: resolvedStamp.Value);
		}

		return replacement.Outcome switch
		{
			FileReplacementOutcome.ExternalFileConflict => ReportExternalConflict(request, document, replacement.ObservedOnDiskStamp),

			FileReplacementOutcome.Canceled => CreateCommitResult(
				request,
				DocumentCommitOutcome.Canceled,
				CreateSnapshotUnderLock(_syncRoot, document)
			),

			// Nothing was written, so the stamp the file shows now may be another program's change, and the tracked stamp stays the one the
			// content was read from; the result carries the observed stamp for the caller.
			FileReplacementOutcome.DestinationExists => CreateWriteFailedResult(request, document, replacement),

			// The write may have happened, so the observed stamp is installed and the next explicit save recovers from it.
			FileReplacementOutcome.ReplacementStateUnknown => CreateCurrentCommitResult(
				request,
				document,
				outcome: DocumentCommitOutcome.ReplacementStateUnknown,
				observedOnDiskStamp: replacement.ObservedOnDiskStamp,
				failure: replacement.Failure
			),

			_ => CreateWriteFailedResult(request, document, replacement),
		};
	}

	// Handles a clean, on-disk commit that has nothing to write: the caller's expectation is validated
	// against the tracked stamp instead of a fresh capture, and a match commits without re-reading the
	// file.
	private DocumentCommitResult ResolveCleanCommitNoOp(DocumentCommitRequest request, LogicalDocument document, DocumentSnapshot capturedSnapshot)
	{
		if (request.ExpectedOnDiskStamp != capturedSnapshot.OnDiskStamp)
		{
			return CreateCommitResult(
				request,
				outcome: DocumentCommitOutcome.ExternalFileConflict,
				snapshot: capturedSnapshot,
				observedOnDiskStamp: capturedSnapshot.OnDiskStamp
			);
		}

		lock (_syncRoot)
			return CreateCommitResult(request, DocumentCommitOutcome.Committed, CreateSnapshot(document));
	}

	// Resolves a conflict in favor of the logical content by committing it over the disk state,
	// forcing the write past the clean-document no-op path.
	private async Task<DocumentConflictResolutionResult> ResolveWithLogicalAsync(
		DocumentConflictResolutionRequest request,
		CancellationToken cancellationToken
	)
	{
		DocumentCommitResult commitResult = await CommitAsync(
				new DocumentCommitRequest(request.Identity, request.ObservedOnDiskStamp),
				forceWrite: true,
				cancellationToken
			)
			.ConfigureAwait(false);

		return CreateConflictResolutionFromCommit(request, commitResult);
	}

	private async Task<DocumentConflictResolutionResult> AdoptDiskAsync(
		DocumentConflictResolutionRequest request,
		AdmittedOperation operation,
		CancellationToken cancellationToken
	)
	{
		LogicalDocument document = operation.Document;

		// The stamp carried by the read describes exactly the bytes that are about to be adopted,
		// so it is the only evidence the adoption needs. Re-capturing the stamp would double the
		// I/O for a large file without closing the race: the file can still change before the
		// adoption below takes the state lock.
		DocumentReadResult read = await _io.ReadDocumentFileAsync(operation.CapturedSnapshot.DocumentUri.GetFilePath(), cancellationToken)
			.ConfigureAwait(false);

		if (read.IsCanceled)
		{
			lock (_syncRoot)
				return CreateConflictResolutionResult(request, DocumentConflictResolutionOutcome.Canceled, CreateSnapshot(document));
		}

		if (!read.HasFile)
		{
			lock (_syncRoot)
			{
				return CreateConflictResolutionResult(
					request,
					outcome: DocumentConflictResolutionOutcome.ReadFailed,
					snapshot: CreateSnapshot(document),
					failure: read.Failure
				);
			}
		}

		FileReadResult file = read.File;

		if (file.OnDiskStamp != request.ObservedOnDiskStamp)
		{
			return CreateConflictResolutionResult(
				request,
				outcome: DocumentConflictResolutionOutcome.ExternalFileConflict,
				snapshot: CreateSnapshotUnderLock(_syncRoot, document),
				observedOnDiskStamp: file.OnDiskStamp,

				failure: new DocumentOperationFailure(
					DocumentOperationFailureCodes.ExternalFileConflict,
					"The disk file changed again after the conflict was observed."
				)
			);
		}

		// The file changed outside the store, so the selector of the document chooses the candidates again from the bytes of this read.
		string content;
		TextFileFormat fileFormat;
		DocumentOperationFailure? decodeFailure;

		try
		{
			decodeFailure = StampedFileWorker.DecodeContent(
				file,
				currentFormat: document.FileFormat,
				documentUri: operation.CapturedSnapshot.DocumentUri,
				selector: document.NoBomEncodingSelector,
				fallback: document.NoBomEncodings,
				lastEncoding: document.LastNoBomEncoding,
				selectorFailureCode: DocumentOperationFailureCodes.ReadFailed,
				out content,
				out fileFormat
			);
		}
		catch (OperationCanceledException)
		{
			// Only the selector of the host can throw it, and a cancellation from there cancels the resolution like the caller's token does.
			lock (_syncRoot)
				return CreateConflictResolutionResult(request, DocumentConflictResolutionOutcome.Canceled, CreateSnapshot(document));
		}

		if (decodeFailure is not null)
		{
			lock (_syncRoot)
			{
				return CreateConflictResolutionResult(
					request,
					outcome: DocumentConflictResolutionOutcome.ReadFailed,
					snapshot: CreateSnapshot(document),
					failure: decodeFailure
				);
			}
		}

		lock (_syncRoot)
		{
			if (document.Version != request.Identity.Version)
			{
				return CreateConflictResolutionResult(
					request,
					outcome: DocumentConflictResolutionOutcome.StaleDocument,
					snapshot: CreateSnapshot(document),
					observedOnDiskStamp: file.OnDiskStamp
				);
			}

			document.AdoptDiskContent(content, fileFormat, file.OnDiskStamp);

			return CreateConflictResolutionResult(
				request,
				outcome: DocumentConflictResolutionOutcome.ResolvedWithDisk,
				snapshot: CreateSnapshot(document),
				observedOnDiskStamp: file.OnDiskStamp
			);
		}
	}

	private DocumentCommitResult InstallCommittedBaseline(
		DocumentCommitRequest request,
		LogicalDocument document,
		DocumentSnapshot capturedSnapshot,
		FileStamp onDiskStamp
	)
	{
		lock (_syncRoot)
		{
			document.InstallBaseline(
				content: capturedSnapshot.Content,
				fileFormat: capturedSnapshot.FileFormat,
				version: capturedSnapshot.Version,
				onDiskStamp
			);

			return CreateCommitResult(
				request,
				outcome: DocumentCommitOutcome.Committed,
				snapshot: CreateSnapshot(document),
				observedOnDiskStamp: onDiskStamp
			);
		}
	}

	// The tracked stamp stays the one the content was read from, so the next commit, the draft base and a reload of
	// the dirty document all still see the conflict; the result carries the observed stamp for the caller.
	private DocumentCommitResult ReportExternalConflict(DocumentCommitRequest request, LogicalDocument document, FileStamp? observedOnDiskStamp)
	{
		lock (_syncRoot)
		{
			return CreateCommitResult(
				request,
				outcome: DocumentCommitOutcome.ExternalFileConflict,
				snapshot: CreateSnapshot(document),
				observedOnDiskStamp
			);
		}
	}

	private DocumentCommitResult CreateWriteFailedResult(DocumentCommitRequest request, LogicalDocument document, FileReplacementResult replacement)
	{
		lock (_syncRoot)
		{
			return CreateCommitResult(
				request,
				outcome: DocumentCommitOutcome.WriteFailed,
				snapshot: CreateSnapshot(document),
				observedOnDiskStamp: replacement.ObservedOnDiskStamp,
				failure: replacement.Failure
			);
		}
	}

	private DocumentCommitResult CreateCurrentCommitResult(
		DocumentCommitRequest request,
		LogicalDocument document,
		DocumentCommitOutcome outcome,
		FileStamp? observedOnDiskStamp,
		DocumentOperationFailure? failure
	)
	{
		lock (_syncRoot)
		{
			if (observedOnDiskStamp.HasValue)
				document.ObserveOnDiskStamp(observedOnDiskStamp.Value);

			return CreateCommitResult(request, outcome, snapshot: CreateSnapshot(document), observedOnDiskStamp, failure);
		}
	}
}
