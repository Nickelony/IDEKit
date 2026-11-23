using System.Diagnostics;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Loads a file as a tracked document, joining an open of the same document that is already in flight.
/// </summary>
/// <remarks>
/// An open holds a reservation for its path from the first decision to the tracked document, so a concurrent
/// open of the path waits for the owner's result instead of loading the file twice. The load is an admitted operation
/// that holds no disk gate, so a disposal requested from inside its file-system read throws instead of waiting
/// for the read.
/// </remarks>
internal sealed class DocumentOpener
{
	private readonly object _syncRoot;
	private readonly DocumentTracker _tracker;
	private readonly OperationGate _operationGate;
	private readonly IDocumentFileSystem _fileSystem;
	private readonly StoreLifetime _lifetime;
	private readonly DocumentStoreTestHooks _testHooks;

	/// <param name="syncRoot">The store's lock, which orders the tracked documents.</param>
	/// <param name="tracker">The tracker of the documents and the reservations.</param>
	/// <param name="operationGate">The gate that admits the load and reports whether the store began stopping.</param>
	/// <param name="fileSystem">The file system the load reads from.</param>
	/// <param name="lifetime">The store lifetime, which a load observes besides the caller's token.</param>
	/// <param name="testHooks">The hooks a test uses to hold an open at its interleaving points.</param>
	internal DocumentOpener(
		object syncRoot,
		DocumentTracker tracker,
		OperationGate operationGate,
		IDocumentFileSystem fileSystem,
		StoreLifetime lifetime,
		DocumentStoreTestHooks testHooks
	)
	{
		_syncRoot = syncRoot;
		_tracker = tracker;
		_operationGate = operationGate;
		_fileSystem = fileSystem;
		_lifetime = lifetime;
		_testHooks = testHooks;
	}

	/// <summary>Opens a file as a tracked document, or reports the document that is already open.</summary>
	/// <param name="filePath">
	/// The path of the file, in the caller's spelling; a <see langword="null"/>, blank or invalid path
	/// reports <c>InvalidPath</c>.
	/// </param>
	/// <param name="options">
	/// Whether a missing path opens as a new document, the format of a new document, and the candidate encodings
	/// for an existing file without a byte-order mark.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the open.</param>
	/// <returns>The outcome and, when a document is open, its snapshot.</returns>
	/// <exception cref="ObjectDisposedException">The store began stopping before the open started.</exception>
	internal async Task<DocumentOpenResult> OpenAsync(string? filePath, DocumentOpenOptions options, CancellationToken cancellationToken)
	{
		if (!DocumentFileConversion.TryCreate(filePath, out DocumentUri? documentUri))
			return new DocumentOpenResult(DocumentOpenOutcome.InvalidPath, null);

		// A pass after the first has already claimed or joined a reservation, so a call that observes disposal at that point is
		// in flight and reports Canceled, as every operation that disposal interrupts does. The first pass has started nothing yet,
		// so it keeps the ObjectDisposedException contract that the entry check enforces.
		bool isInFlight = false;

		while (true)
		{
			OpenLoopDirective directive;

			lock (_syncRoot)
				directive = DecideOpenStep(documentUri, isInFlight);

			if (directive.Result is not null)
				return directive.Result;

			if (directive.PendingWait is { } pendingWait)
			{
				if (!await TryWaitForResolutionAsync(pendingWait, cancellationToken).ConfigureAwait(false))
					return new DocumentOpenResult(DocumentOpenOutcome.Canceled, null);

				isInFlight = true;
				continue;
			}

			// Every path that reaches this point holds a reservation: either one that was already
			// registered for the path or the one created above for this call.
			OpenReservation reservation = directive.Reservation ?? throw new UnreachableException("An open reservation was expected for this path.");

			if (!directive.IsLoader)
			{
				// Another open owns the load for this path: wait for its result and re-evaluate the path in
				// this loop. The wait is iterative rather than recursive, so many competing callers cannot
				// build a call stack; a loader that failed or was canceled makes this call a fresh attempt.
				DocumentOpenResult ownerResult;

				try
				{
					ownerResult = await reservation.Completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					return new DocumentOpenResult(DocumentOpenOutcome.Canceled, null);
				}

				if (ownerResult.Outcome == DocumentOpenOutcome.Opened)
				{
					_testHooks.OpenWaiterBeforeRecheck?.Invoke();

					// The owner's snapshot is stale by now, so the document is re-checked under the state
					// lock: the caller gets AlreadyOpen only while the same instance is still tracked with
					// no delete in flight; otherwise, the loop re-evaluates the path like any waiter.
					lock (_syncRoot)
					{
						if (_tracker.TryGetDocument(documentUri, out LogicalDocument? document) && !_tracker.IsDeleteActive(document))
							return new DocumentOpenResult(DocumentOpenOutcome.AlreadyOpen, CreateSnapshot(document));
					}
				}

				isInFlight = true;
				continue;
			}

			OperationLease operation = directive.Operation ?? throw new UnreachableException("A loading open must be admitted as an operation.");

			try
			{
				return await LoadReservedDocumentAsync(documentUri, filePath, options, reservation, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				_operationGate.Complete(operation);
			}
		}
	}

	// Waits for a pending store operation to resolve: a delete, a destination reservation, a folder operation, or an earlier open
	// of the same path. Returns false when the caller's token canceled the wait, and the caller then reports Canceled without
	// inspecting the outcome of the operation.
	private static async Task<bool> TryWaitForResolutionAsync(Task pendingOperation, CancellationToken cancellationToken)
	{
		try
		{
			await pendingOperation.WaitAsync(cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
	}

	// Requires the store lock. Decides what one pass of the open loop does for a path: returns a completed result, waits for a
	// pending operation, or holds the reservation that makes this call the loader or joins it to the owner of an existing load.
	private OpenLoopDirective DecideOpenStep(DocumentUri documentUri, bool isInFlight)
	{
		// A pass flagged isInFlight reports Canceled once the store stops, because an earlier pass already claimed or joined a
		// reservation. The first pass throws instead.
		if (isInFlight && _operationGate.IsStopping)
			return new OpenLoopDirective { Result = new DocumentOpenResult(DocumentOpenOutcome.Canceled, null) };

		_operationGate.ThrowIfStopping();

		if (_tracker.TryGetDocument(documentUri, out LogicalDocument? document))
		{
			// A delete holds the document gate, so operations that need that gate report
			// OperationInProgress while it is in flight. Reporting the document as already open would
			// hand the caller an instance that the in-flight delete is about to remove, so wait for the
			// delete to resolve and re-evaluate the path instead.
			if (_tracker.TryGetDeleteReservation(document, out DeleteReservation? deletion))
				return new OpenLoopDirective { PendingWait = deletion.Completion.Task };

			return new OpenLoopDirective { Result = new DocumentOpenResult(DocumentOpenOutcome.AlreadyOpen, CreateSnapshot(document)) };
		}

		// The path is reserved as the destination of an in-flight move or save-as: wait for that
		// operation to resolve and re-evaluate the path.
		if (_tracker.TryGetDestinationReservation(documentUri, out DestinationReservation? destinationReservation))
			return new OpenLoopDirective { PendingWait = destinationReservation.Completion.Task };

		// Another open owns the load for this path: wait for its result instead of loading
		// the same file twice.
		if (_tracker.TryGetOpenReservation(documentUri, out OpenReservation? existingReservation))
			return new OpenLoopDirective { Reservation = existingReservation };

		// The path is inside a folder whose rename or recursive delete is in flight: wait for it to resolve, then re-evaluate.
		// A load that resumes reads the post-operation state, so a vacated source path after a rename is created as a new empty
		// document when the file is gone.
		if (_tracker.FindFolderOperationUnder(documentUri.LocalPath) is { } folderOperation)
			return new OpenLoopDirective { PendingWait = folderOperation.Completion.Task };

		OpenReservation reservation = _tracker.ReserveOpen(documentUri);

		// The load is admitted without a disk gate, so a disposal requested from inside its file-system read throws instead of
		// waiting for the read.
		OperationLease operation = _operationGate.Admit([]);

		return new OpenLoopDirective
		{
			Reservation = reservation,
			Operation = operation,
			IsLoader = true,
		};
	}

	// The directive that one pass of the open loop takes under the store lock. It holds a completed result to return, a pending
	// signal to wait on, or the reservation this call holds, with whether this call owns the load and the operation that admits it.
	private readonly struct OpenLoopDirective
	{
		internal DocumentOpenResult? Result { get; init; }
		internal Task? PendingWait { get; init; }
		internal OpenReservation? Reservation { get; init; }
		internal OperationLease? Operation { get; init; }
		internal bool IsLoader { get; init; }
	}

	private async Task<DocumentOpenResult> LoadReservedDocumentAsync(
		DocumentUri documentUri,
		string filePath,
		DocumentOpenOptions options,
		OpenReservation reservation,
		CancellationToken cancellationToken
	)
	{
		DocumentOpenResult result;

		using (CancellationTokenSource linkedCancellation = _lifetime.CreateLinkedCancellation(cancellationToken))
		{
			try
			{
				linkedCancellation.Token.ThrowIfCancellationRequested();

				FileReadResult file = await _fileSystem.ReadAsync(documentUri.GetFilePath(), linkedCancellation.Token).ConfigureAwait(false);

				linkedCancellation.Token.ThrowIfCancellationRequested();

				if (file.IsDirectory)
				{
					// A folder is not a document: tracking it would produce a document whose writes and
					// deletes can never succeed. The path is rejected with a dedicated outcome instead of
					// being tracked as a new empty document for a missing file.
					result = new DocumentOpenResult(DocumentOpenOutcome.IsDirectory, null);
					CompleteOpenReservation(documentUri, reservation, result);

					return result;
				}

				if (!file.OnDiskStamp.Exists && !options.CreateIfMissing)
				{
					// The caller requires an existing file; opening the path as new content would
					// silently turn a missing file into a tracked document.
					result = new DocumentOpenResult(DocumentOpenOutcome.NotFound, null);
					CompleteOpenReservation(documentUri, reservation, result);

					return result;
				}

				// The options may choose the candidates from the path and the bytes of this read, so a file never needs a second read to pick
				// its encoding.
				DocumentOperationFailure? decodeFailure = StampedFileWorker.DecodeContent(
					file,
					currentFormat: options.NewFileFormat,
					documentUri: documentUri,
					selector: options.SelectNoBomEncodings,
					fallback: options.NoBomEncodings,
					lastEncoding: null,
					selectorFailureCode: DocumentOperationFailureCodes.LoadFailed,
					out string content,
					out TextFileFormat fileFormat
				);

				if (decodeFailure is not null)
				{
					result = new DocumentOpenResult(DocumentOpenOutcome.LoadFailed, null, decodeFailure);
					CompleteOpenReservation(documentUri, reservation, result);

					return result;
				}

				lock (_syncRoot)
				{
					if (_operationGate.IsStopping)
					{
						result = new DocumentOpenResult(DocumentOpenOutcome.Canceled, null);
					}
					else
					{
						LogicalDocument document = new(
							syncRoot: _syncRoot,
							documentKey: new DocumentKey(Guid.NewGuid()),
							documentUri,
							displayName: filePath,
							content,
							fileFormat,
							onDiskStamp: file.OnDiskStamp,
							noBomEncodings: options.NoBomEncodings,
							noBomEncodingSelector: options.SelectNoBomEncodings
						);

						// The snapshot is created before the document becomes tracked: an exception while
						// snapshotting must not leave a tracked document behind a reported load failure.
						DocumentSnapshot snapshot = CreateSnapshot(document);

						_tracker.AddDocument(documentUri, document);
						result = new DocumentOpenResult(DocumentOpenOutcome.Opened, snapshot);
					}

					_tracker.CompleteOpenReservation(documentUri, reservation, result);
				}
			}
			catch (OperationCanceledException)
			{
				result = new DocumentOpenResult(DocumentOpenOutcome.Canceled, null);
				CompleteOpenReservation(documentUri, reservation, result);
			}
			catch (Exception exception)
			{
				// The failure code follows the classification that a reload uses, so a permission or encoding problem reads the same
				// from an open and from a reload.
				result = new DocumentOpenResult(
					DocumentOpenOutcome.LoadFailed,
					null,

					new DocumentOperationFailure(
						DocumentOperationFailureCodes.ClassifyReadFailure(exception, DocumentOperationFailureCodes.LoadFailed),
						exception.Message,
						exception
					)
				);

				CompleteOpenReservation(documentUri, reservation, result);
			}
		}

		return result;
	}

	private void CompleteOpenReservation(DocumentUri documentUri, OpenReservation reservation, DocumentOpenResult result)
	{
		lock (_syncRoot)
			_tracker.CompleteOpenReservation(documentUri, reservation, result);
	}
}
