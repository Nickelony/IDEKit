using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;
using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Adopts a file's content into a tracked document, or reports the conflict when the document has unsaved changes.
/// </summary>
/// <remarks>
/// Every operation runs through the <see cref="AdmittedOperationRunner"/>, so a document has at most one file
/// operation in flight. Reads run outside the store lock, and the tracked document changes only under it.
/// </remarks>
internal sealed class DocumentReloader
{
	private readonly object _syncRoot;
	private readonly OperationGate _operationGate;
	private readonly AdmittedOperationRunner _runner;
	private readonly IDocumentFileSystem _fileSystem;
	private readonly StampedFileWorker _io;
	private readonly StoreLifetime _lifetime;

	/// <param name="syncRoot">The store's lock, which orders the tracked documents.</param>
	/// <param name="operationGate">The gate that reports whether the store began stopping.</param>
	/// <param name="runner">The runner that admits each operation.</param>
	/// <param name="fileSystem">The file system a dirty reload captures its stamp from.</param>
	/// <param name="io">The file work that reads a document's file.</param>
	/// <param name="lifetime">The store lifetime, which a dirty reload observes besides the caller's token.</param>
	internal DocumentReloader(
		object syncRoot,
		OperationGate operationGate,
		AdmittedOperationRunner runner,
		IDocumentFileSystem fileSystem,
		StampedFileWorker io,
		StoreLifetime lifetime
	)
	{
		_syncRoot = syncRoot;
		_operationGate = operationGate;
		_runner = runner;
		_fileSystem = fileSystem;
		_io = io;
		_lifetime = lifetime;
	}

	/// <summary>
	/// Adopts the file's content into a document, or reports the conflict when the document is dirty.
	/// </summary>
	/// <param name="request">The reload request.</param>
	/// <param name="cancellationToken">A token that can cancel the reload.</param>
	/// <returns>The outcome and the snapshot of the document after the reload.</returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal Task<DocumentReloadResult> ReloadAsync(DocumentReloadRequest request, CancellationToken cancellationToken)
	{
		return _runner.RunAsync(
			new AdmittedOperationDescriptor<DocumentReloadResult>
			{
				Identity = request.Identity,
				RequiresFile = true,
				Cancellation = AdmittedOperationCancellationMode.Caller,

				CreateRefusal = begin =>
					DocumentOutcomeConversion.ToFailureResult(
						begin,
						documentNotFound: DocumentReloadOutcome.DocumentNotFound,
						staleDocumentInstance: DocumentReloadOutcome.StaleDocumentInstance,
						staleDocument: DocumentReloadOutcome.StaleDocument,
						notOnDisk: DocumentReloadOutcome.NotOnDisk,
						operationInProgress: DocumentReloadOutcome.OperationInProgress,
						factory: (outcome, snapshot) => CreateReloadResult(request, outcome, snapshot)
					),

				ExecuteAsync = (operation, token) =>
					operation.CapturedSnapshot.IsDirty ? ReloadDirtyAsync(request, operation, token) : ReloadCleanAsync(request, operation, token),
			},

			cancellationToken
		);
	}

	// Reloads a dirty document by comparing the file's stamp with the tracked one, under the per-document disk gate.
	// The gate keeps a commit, a move or a delete of the same document from replacing the file while the stamp is read,
	// and the registration makes disposal wait for the capture, which the lifetime's cancellation ends.
	private async Task<DocumentReloadResult> ReloadDirtyAsync(
		DocumentReloadRequest request,
		AdmittedOperation operation,
		CancellationToken cancellationToken
	)
	{
		LogicalDocument document = operation.Document;
		DocumentSnapshot capturedSnapshot = operation.CapturedSnapshot;

		using CancellationTokenSource linkedCancellation = _lifetime.CreateLinkedCancellation(cancellationToken);

		try
		{
			// A requested encoding asks for a re-decode that unsaved changes forbid, so the file is not touched for it.
			FileStamp? observedStamp = request.Encoding is null
				? await _fileSystem.CaptureStampAsync(capturedSnapshot.DocumentUri.GetFilePath(), linkedCancellation.Token).ConfigureAwait(false)
				: null;

			lock (_syncRoot)
				return ResolveDirtyReload(request, document, observedStamp);
		}
		catch (OperationCanceledException)
		{
			return CreateReloadResult(request, DocumentReloadOutcome.Canceled, capturedSnapshot);
		}
		catch (Exception exception)
		{
			return CreateReloadResult(
				request,
				outcome: DocumentReloadOutcome.ReadFailed,
				snapshot: capturedSnapshot,

				failure: new DocumentOperationFailure(
					DocumentOperationFailureCodes.ClassifyReadFailure(exception, DocumentOperationFailureCodes.ReadFailed),
					exception.Message,
					exception
				)
			);
		}
	}

	// Requires the store lock. Maps the stamp captured for a dirty reload to the reload outcome. The reload holds the
	// document's disk gate, so no file operation changed its file, its stamp or its tracked identity since the capture
	// began; a stop and an edit of the logical content are the changes left to re-check.
	private DocumentReloadResult ResolveDirtyReload(DocumentReloadRequest request, LogicalDocument document, FileStamp? observedStamp)
	{
		// Disposal cancels the capture, but a capture that finished first resolves here, so a stop that began meanwhile
		// reports the canceled outcome instead of a comparison that disposal is about to discard.
		if (_operationGate.IsStopping)
		{
			return CreateReloadResult(
				request,
				outcome: DocumentReloadOutcome.Canceled,
				snapshot: CreateSnapshot(document),
				observedOnDiskStamp: observedStamp
			);
		}

		// An edit takes no disk gate, so the logical content can change while the stamp is captured.
		if (document.Version != request.Identity.Version)
		{
			return CreateReloadResult(
				request,
				outcome: DocumentReloadOutcome.StaleDocument,
				snapshot: CreateSnapshot(document),
				observedOnDiskStamp: observedStamp
			);
		}

		// The caller asked for a re-decode, which adopting the disk would need and unsaved changes forbid. Reporting the stamp
		// comparison instead would tell the caller that the file was read with the requested encoding.
		if (request.Encoding is not null)
			return CreateReloadResult(request, outcome: DocumentReloadOutcome.UnsavedChanges, snapshot: CreateSnapshot(document));

		// Nothing changed externally since the store last observed the file: a dirty document has
		// nothing to reload, and a spurious watcher event must not raise a conflict prompt.
		if (observedStamp == document.OnDiskStamp)
		{
			return CreateReloadResult(
				request,
				outcome: DocumentReloadOutcome.Unchanged,
				snapshot: CreateSnapshot(document),
				observedOnDiskStamp: observedStamp
			);
		}

		// The observed stamp is not installed on the document; callers resolve the conflict with the stamp carried by this result.
		return CreateReloadResult(
			request,
			outcome: DocumentReloadOutcome.ExternalFileConflict,
			snapshot: CreateSnapshot(document),
			observedOnDiskStamp: observedStamp
		);
	}

	// Reloads a clean document by reading its content under the per-document disk gate and installing
	// the read as the new persisted baseline.
	private async Task<DocumentReloadResult> ReloadCleanAsync(
		DocumentReloadRequest request,
		AdmittedOperation operation,
		CancellationToken cancellationToken
	)
	{
		LogicalDocument document = operation.Document;

		DocumentReadResult read = await _io.ReadDocumentFileAsync(operation.CapturedSnapshot.DocumentUri.GetFilePath(), cancellationToken)
			.ConfigureAwait(false);

		if (read.IsCanceled)
		{
			lock (_syncRoot)
				return CreateReloadResult(request, DocumentReloadOutcome.Canceled, CreateSnapshot(document));
		}

		if (!read.HasFile)
		{
			lock (_syncRoot)
			{
				return CreateReloadResult(
					request,
					outcome: DocumentReloadOutcome.ReadFailed,
					snapshot: CreateSnapshot(document),
					failure: read.Failure
				);
			}
		}

		FileReadResult file = read.File;

		// A requested encoding decodes the file's bytes. A file system that decodes inside its read leaves nothing for that encoding
		// to decode, so the reload fails instead of reporting a decode that did not happen.
		if (request.Encoding is not null && file.RawBytes is null && file.OnDiskStamp.Exists)
		{
			lock (_syncRoot)
			{
				return CreateReloadResult(
					request,
					outcome: DocumentReloadOutcome.ReadFailed,
					snapshot: CreateSnapshot(document),

					failure: new DocumentOperationFailure(
						DocumentOperationFailureCodes.EncodingNotApplicable,
						"The file system returned decoded content, so the requested encoding has no bytes to decode."
					)
				);
			}
		}

		// A plain reload of a file whose stamp the store tracks adopts nothing, so it reports Unchanged without decoding: an encoding that
		// does not fit the bytes must not fail a reload that has nothing to read.
		if (request.Encoding is null)
		{
			lock (_syncRoot)
			{
				DocumentReloadResult? settled = ResolveUnadoptedReload(request, document, file, content: null, fileFormat: default);

				if (settled is not null)
					return settled;
			}
		}

		// A requested encoding replaces the document's candidates for this read only. Without one, the file may have been rewritten in
		// another encoding, so the selector of the document chooses again from the bytes of this read.
		// A missing file has no on-disk format to adopt: the document keeps its current format.
		string content;
		TextFileFormat fileFormat;
		DocumentOperationFailure? decodeFailure;

		try
		{
			if (request.Encoding is { } requestedEncoding)
			{
				decodeFailure = StampedFileWorker.DecodeContent(
					file,
					currentFormat: document.FileFormat,
					noBomEncodings: [requestedEncoding],
					out content,
					out fileFormat
				);
			}
			else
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
		}
		catch (OperationCanceledException)
		{
			// Only the selector of the host can throw it, and a cancellation from there cancels the reload like the caller's token does.
			lock (_syncRoot)
				return CreateReloadResult(request, DocumentReloadOutcome.Canceled, CreateSnapshot(document));
		}

		if (decodeFailure is not null)
		{
			lock (_syncRoot)
			{
				return CreateReloadResult(
					request,
					outcome: DocumentReloadOutcome.ReadFailed,
					snapshot: CreateSnapshot(document),
					failure: decodeFailure
				);
			}
		}

		lock (_syncRoot)
		{
			DocumentReloadResult? unadopted = ResolveUnadoptedReload(request, document, file, content, fileFormat);

			if (unadopted is not null)
				return unadopted;

			// A file that is gone leaves nothing to adopt, and an editor may hold the last copy of its text, so the document keeps the text and
			// only records that the file is missing, which a later commit writes again.
			if (!file.OnDiskStamp.Exists)
			{
				document.ObserveOnDiskStamp(file.OnDiskStamp);

				return CreateReloadResult(
					request,
					outcome: DocumentReloadOutcome.FileMissing,
					snapshot: CreateSnapshot(document),
					observedOnDiskStamp: file.OnDiskStamp
				);
			}

			document.AdoptDiskContent(content, fileFormat, file.OnDiskStamp);
			RememberRequestedEncoding(document, request, fileFormat);

			return CreateReloadResult(
				request,
				outcome: DocumentReloadOutcome.Reloaded,
				snapshot: CreateSnapshot(document),
				observedOnDiskStamp: file.OnDiskStamp
			);
		}
	}

	// Requires the store lock. Returns the outcome of a read that adopts nothing, which is canceled, stale or unchanged, or null
	// when the read must be adopted.
	private DocumentReloadResult? ResolveUnadoptedReload(
		DocumentReloadRequest request,
		LogicalDocument document,
		FileReadResult file,
		string? content,
		TextFileFormat fileFormat
	)
	{
		// A file system that does not observe the lifetime token could let the read complete after disposal, so disposal is
		// re-checked here, before the document changes. The Canceled outcome must not depend on the file system.
		if (_operationGate.IsStopping)
		{
			return CreateReloadResult(
				request,
				outcome: DocumentReloadOutcome.Canceled,
				snapshot: CreateSnapshot(document),
				observedOnDiskStamp: file.OnDiskStamp
			);
		}

		if (document.Version != request.Identity.Version)
		{
			return CreateReloadResult(
				request,
				outcome: DocumentReloadOutcome.StaleDocument,
				snapshot: CreateSnapshot(document),
				observedOnDiskStamp: file.OnDiskStamp
			);
		}

		// The unchanged outcome is defined by the tracked stamp, not by the caller's expectation. A file whose stamp matches the
		// store's record needs no adoption, and an expectation that matches the disk while the tracked stamp does not means the
		// file changed since the store observed it.
		if (file.OnDiskStamp != document.OnDiskStamp)
			return null;

		// A requested encoding re-reads an unchanged file, so the reload is a no-op only when the decoded content (null before any
		// decode) equals what the document already holds.
		if (request.Encoding is not null && (content is null || !DecodesToDocument(document, content, fileFormat)))
			return null;

		RememberRequestedEncoding(document, request, fileFormat);

		return CreateReloadResult(
			request,
			outcome: DocumentReloadOutcome.Unchanged,
			snapshot: CreateSnapshot(document),
			observedOnDiskStamp: file.OnDiskStamp
		);
	}

	// Requires the store lock. The encoding a reload was asked for becomes the only candidate for later reloads, but only when that
	// encoding decoded the bytes, so a watcher reload keeps the user's choice.
	private static void RememberRequestedEncoding(LogicalDocument document, DocumentReloadRequest request, TextFileFormat decodedFormat)
	{
		// A later decode failure fails that reload instead of trying the candidates the document was opened with, because a fallback
		// would show the file in an encoding the user did not choose, and a save would write that text back.
		if (request.Encoding is { } requestedEncoding && !decodedFormat.HasBom && decodedFormat.Encoding == requestedEncoding)
			document.RestrictNoBomEncodings(requestedEncoding);
	}

	private static bool DecodesToDocument(LogicalDocument document, string content, TextFileFormat fileFormat) =>
		fileFormat == document.FileFormat && string.Equals(content, document.Content, StringComparison.Ordinal);
}
