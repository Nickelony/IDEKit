using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>Runs a folder rename or a recursive delete over every tracked document under a folder.</summary>
/// <remarks>
/// <para>
/// An operation publishes its folder reservation before it validates anything, so an open for a path in the subtree
/// waits and a file rename into the subtree reports a busy destination from then on. It acquires the disk
/// gate of every tracked descendant without waiting, registers as one admitted operation
/// that holds them, and checks each descendant's stamp before the file system moves or deletes the tree.
/// </para>
/// <para>
/// Every exit releases what the operation published, in the order the gates require: the plan's own reservations,
/// then the operation and its gates, then the folder reservation. A release that throws does not skip the ones
/// after it.
/// </para>
/// </remarks>
internal sealed class FolderOperationRunner
{
	private readonly object _syncRoot;
	private readonly DocumentTracker _tracker;
	private readonly OperationGate _operationGate;
	private readonly DocumentStoreTestHooks _testHooks;
	private readonly DocumentIdentityPolicy _identityPolicy;
	private readonly DocumentUriComparer _comparer;
	private readonly IDocumentFileSystem _fileSystem;
	private readonly StampedFileWorker _io;
	private readonly StoreLifetime _lifetime;

	/// <param name="syncRoot">The store's lock, which also orders the tracker and the operation gate.</param>
	/// <param name="tracker">The tracker of the documents and the reservations.</param>
	/// <param name="operationGate">The gate that registers the operation and releases the reservations.</param>
	/// <param name="testHooks">The hooks a test uses to hold the operation at its interleaving points.</param>
	/// <param name="options">
	/// The document store options whose identity policy decides whether two URIs name one document, and which paths lie
	/// under a folder.
	/// </param>
	/// <param name="fileSystem">The file system that moves and deletes the folder.</param>
	/// <param name="io">The file work that scans the descendant stamps and resolves the moved stamps.</param>
	/// <param name="lifetime">The store lifetime, which an operation observes besides the caller's token.</param>
	internal FolderOperationRunner(
		object syncRoot,
		DocumentTracker tracker,
		OperationGate operationGate,
		DocumentStoreTestHooks testHooks,
		DocumentStoreOptions options,
		IDocumentFileSystem fileSystem,
		StampedFileWorker io,
		StoreLifetime lifetime
	)
	{
		_syncRoot = syncRoot;
		_tracker = tracker;
		_operationGate = operationGate;
		_testHooks = testHooks;
		_identityPolicy = options.IdentityPolicy;
		_comparer = _identityPolicy.Comparer;
		_fileSystem = fileSystem;
		_io = io;
		_lifetime = lifetime;
	}

	/// <summary>Renames a folder and rebases every tracked document under it.</summary>
	/// <param name="request">The rename request.</param>
	/// <param name="cancellationToken">A token that can cancel the rename.</param>
	/// <returns>The outcome and the snapshots of the affected documents.</returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal async Task<DocumentFolderRenameResult> RenameAsync(DocumentFolderRenameRequest request, CancellationToken cancellationToken)
	{
		// Only a path that cannot be normalized is invalid. A destination that normalizes to the source folder is a no-op that
		// reports Unchanged, compared on the normalized paths, so equivalent spellings (a trailing separator or a "." segment)
		// are covered. A case-only difference is a real rename, which the file system completes on a case-insensitive target
		// through an intermediate rename.
		if (
			!LocalPath.TryNormalize(request.SourceFolderPath, out string sourceFolderId)
			|| !LocalPath.TryNormalize(request.DestinationFolderPath, out string destinationFolderId)
		)
		{
			return CreateFolderRenameResult(request, DocumentFolderRenameOutcome.InvalidPath, []);
		}

		// A destination that normalizes to the source folder is already at the requested location.
		// The result mirrors the file rename Unchanged outcome and carries the current snapshots; it
		// needs no folder reservation because nothing moves.
		lock (_syncRoot)
		{
			_operationGate.ThrowIfStopping();

			if (string.Equals(sourceFolderId, destinationFolderId, StringComparison.Ordinal))
			{
				return CreateFolderRenameResult(
					request,
					DocumentFolderRenameOutcome.Unchanged,
					CreateSnapshots(_tracker.CollectDescendants(sourceFolderId))
				);
			}
		}

		// A canceled call returns before it publishes a reservation; the result carries the current
		// descendant snapshots like the in-progress cancellation paths below.
		if (cancellationToken.IsCancellationRequested)
		{
			lock (_syncRoot)
			{
				_operationGate.ThrowIfStopping();

				return CreateFolderRenameResult(
					request,
					DocumentFolderRenameOutcome.Canceled,
					CreateSnapshots(_tracker.CollectDescendants(sourceFolderId))
				);
			}
		}

		List<DestinationReservation> reservations = [];

		Plan<DocumentFolderRenameResult> plan = new()
		{
			Validate = (documents, ownOperation) => ValidateRename(request, documents, sourceFolderId, destinationFolderId, ownOperation),
			PostGateSetup = documents => ReserveRebasedDestinations(documents, sourceFolderId, destinationFolderId, reservations),

			RunAsync = (documents, linkedCancellation) =>
				RunFolderRenameAsync(
					request,
					sourceFolderId,
					destinationFolderId,
					destinationUris: ComputeRebasedDestinations(documents, sourceFolderId, destinationFolderId),
					documents,
					linkedCancellation
				),

			CreateAbortResult = (documents, reason, conflictFilePath, exception) =>
				CreateRenameAbortResult(request, sourceFolderId, documents, reason, conflictFilePath, exception),

			ReleaseReservations = () =>
			{
				foreach (DestinationReservation reservation in reservations)
					_operationGate.CompleteDestinationReservation(reservation);

				reservations.Clear();
			},
		};

		return await RunAsync(folderId: sourceFolderId, destinationFolderId, plan, cancellationToken).ConfigureAwait(false);
	}

	// Requires the store lock. Rejects a rename whose destination collides with a tracked document or another active operation, before any
	// gate is acquired, so every document stays untouched; returns null to proceed.
	private DocumentFolderRenameResult? ValidateRename(
		DocumentFolderRenameRequest request,
		List<LogicalDocument> documents,
		string sourceFolderId,
		string destinationFolderId,
		FolderOperationReservation ownOperation
	)
	{
		List<DocumentUri> destinationUris = ComputeRebasedDestinations(documents, sourceFolderId, destinationFolderId);

		// Two documents that a case-sensitive volume tells apart can name one document in the volume that receives them, and the move
		// would leave the store tracking only one of them.
		if (destinationUris.Distinct(_comparer).Count() != destinationUris.Count)
			return CreateFolderRenameResult(request, DocumentFolderRenameOutcome.DestinationTracked, CreateSnapshots(documents));

		// The move relocates the whole subtree, so the destination is scoped as a subtree, not
		// per rebased document: any tracked document outside the moving set at or below the destination
		// folder is a collision.
		HashSet<LogicalDocument> movingDocuments = [.. documents];

		foreach (LogicalDocument tracked in _tracker.Documents)
		{
			if (
				!movingDocuments.Contains(tracked)
				&& tracked.DocumentUri.LocalPath is { } trackedPath
				&& _comparer.IsFolderOrDescendant(trackedPath, destinationFolderId)
			)
			{
				return CreateFolderRenameResult(request, DocumentFolderRenameOutcome.DestinationTracked, CreateSnapshots(documents));
			}
		}

		// Another rename or recursive delete that covers the destination folder, or a rebased
		// path, collected its subtree before this rename reserved anything, so both operations
		// would run against the same subtree. Only this rename's own reservation is excluded: it
		// covers the destination when the destination lies inside the source folder.
		if (_tracker.FindFolderOperationUnder(destinationFolderId, except: ownOperation) is not null)
			return CreateFolderRenameResult(request, DocumentFolderRenameOutcome.DestinationBusy, CreateSnapshots(documents));

		// A load or a write that is in flight below the destination would land while the move brings files there, and the loads that start
		// from now on wait behind this operation's reservation of the destination subtree.
		if (_tracker.HasOpenOrDestinationReservationUnder(destinationFolderId))
			return CreateFolderRenameResult(request, DocumentFolderRenameOutcome.DestinationBusy, CreateSnapshots(documents));

		foreach (DocumentUri destinationUri in destinationUris)
		{
			// A reserved destination, and an open that already holds a reservation for a destination descendant, would add a document while the
			// folder move runs; the reservations created below exclude later opens.
			if (_tracker.IsDestinationUnavailable(destinationUri, except: ownOperation))
				return CreateFolderRenameResult(request, DocumentFolderRenameOutcome.DestinationBusy, CreateSnapshots(documents));
		}

		return null;
	}

	// Requires the store lock. Reserves each distinct rebased destination, so a later open of one waits for the move.
	private void ReserveRebasedDestinations(
		List<LogicalDocument> documents,
		string sourceFolderId,
		string destinationFolderId,
		List<DestinationReservation> reservations
	)
	{
		foreach (DocumentUri destinationUri in ComputeRebasedDestinations(documents, sourceFolderId, destinationFolderId).Distinct(_comparer))
		{
			DestinationReservation reservation = _tracker.ReserveDestination(destinationUri);
			reservations.Add(reservation);
		}
	}

	private DocumentFolderRenameResult CreateRenameAbortResult(
		DocumentFolderRenameRequest request,
		string sourceFolderId,
		List<LogicalDocument> documents,
		AbortReason reason,
		string? conflictFilePath,
		Exception? exception
	)
	{
		return reason switch
		{
			AbortReason.Disposed => CreateFolderRenameResult(request, DocumentFolderRenameOutcome.Canceled, []),

			AbortReason.Canceled => CreateFolderRenameResult(
				request,
				DocumentFolderRenameOutcome.Canceled,
				CreateCancellationSnapshots(documents, sourceFolderId)
			),

			AbortReason.OperationInProgress => CreateFolderRenameResult(
				request,
				DocumentFolderRenameOutcome.OperationInProgress,
				CreateSnapshots(documents)
			),

			AbortReason.ExternalFileConflict => CreateFolderRenameResult(
				request,
				outcome: DocumentFolderRenameOutcome.ExternalFileConflict,
				snapshots: CreateSnapshotsUnderLock(documents),

				failure: new DocumentOperationFailure(
					DocumentOperationFailureCodes.ExternalFileConflict,
					$"The tracked descendant '{conflictFilePath}' changed before the folder rename."
				)
			),

			_ => CreateFolderRenameResult(
				request,
				outcome: DocumentFolderRenameOutcome.MoveFailed,
				snapshots: CreateSnapshotsUnderLock(documents),

				failure: DocumentOperationFailure.FromException(exception!, DocumentOperationFailureCodes.MoveFailed)
			),
		};
	}

	// Computes the rebase targets for a folder rename in document order. The runner validates, sets
	// up reservations, and executes with the same document list, so each step computes the targets from
	// its own list instead of sharing a mutated capture; the computation is pure, so a repeated
	// validation produces the same list instead of accumulating duplicates.
	private List<DocumentUri> ComputeRebasedDestinations(List<LogicalDocument> documents, string sourceFolderId, string destinationFolderId)
	{
		List<DocumentUri> destinationUris = new(documents.Count);

		foreach (LogicalDocument document in documents)
			destinationUris.Add(DocumentUri.FromLocalPath(Rebase(document.DocumentUri.GetFilePath(), sourceFolderId, destinationFolderId)));

		return destinationUris;
	}

	// Moves the path of a collected document from the source folder onto the destination. The collection used the same containment, by the case
	// rule of the volume that holds each document, so a path outside the source folder is a bug in the store.
	private string Rebase(string documentPath, string sourceFolderId, string destinationFolder)
	{
		if (!_comparer.TryGetRelativePath(documentPath, sourceFolderId, out string relativePath))
			throw new InvalidOperationException($"The document '{documentPath}' is neither '{sourceFolderId}' nor beneath it.");

		return Path.Combine(destinationFolder, relativePath);
	}

	/// <summary>Deletes a folder recursively and stops tracking every document under it.</summary>
	/// <param name="request">The delete request.</param>
	/// <param name="cancellationToken">A token that can cancel the delete.</param>
	/// <returns>The outcome and the snapshots of the removed documents.</returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal async Task<DocumentFolderDeleteResult> DeleteAsync(DocumentFolderDeleteRequest request, CancellationToken cancellationToken)
	{
		if (!LocalPath.TryNormalize(request.FolderPath, out string folderId))
			return CreateFolderDeleteResult(request, DocumentFolderDeleteOutcome.InvalidPath, []);

		// A canceled call returns before it publishes a reservation; the result carries the current
		// descendant snapshots like the in-progress cancellation paths below.
		if (cancellationToken.IsCancellationRequested)
		{
			lock (_syncRoot)
			{
				_operationGate.ThrowIfStopping();

				return CreateFolderDeleteResult(
					request,
					DocumentFolderDeleteOutcome.Canceled,
					CreateSnapshots(_tracker.CollectDescendants(folderId))
				);
			}
		}

		List<LogicalDocument> reservedDocuments = [];

		Plan<DocumentFolderDeleteResult> plan = new()
		{
			// The gates and the delete reservations are taken under the same lock, so no document can change after this check.
			Validate = (documents, _) => HasUnexpectedDocument(request, documents)
				? CreateFolderDeleteResult(request, DocumentFolderDeleteOutcome.StaleVersion, CreateSnapshots(documents))
				: null,

			PostGateSetup = documents =>
			{
				// The delete reservations are published only after every gate is acquired, so a failed gate acquisition
				// cannot leave an earlier document rejecting Replace with OperationInProgress. The loop runs under the
				// state lock, so Replace never observes a partially reserved batch.
				foreach (LogicalDocument document in documents)
				{
					_tracker.ReserveDelete(document);
					reservedDocuments.Add(document);
				}
			},

			RunAsync = (documents, linkedCancellation) => RunFolderDeleteAsync(request, folderId, documents, linkedCancellation),

			CreateAbortResult = (documents, reason, conflictFilePath, exception) =>
				CreateDeleteAbortResult(request, folderId, documents, reason, conflictFilePath, exception),

			ReleaseReservations = () =>
			{
				// Only the reservations this call published are completed. A collected descendant that was never
				// reserved belongs to a concurrent operation that owns its reservation, and completing that
				// reservation here would release the operation's parked open callers early.
				lock (_syncRoot)
				{
					foreach (LogicalDocument document in reservedDocuments)
						_tracker.CompleteDelete(document);

					reservedDocuments.Clear();
				}
			},
		};

		return await RunAsync(folderId, destinationFolderId: null, plan, cancellationToken).ConfigureAwait(false);
	}

	private static bool HasUnexpectedDocument(DocumentFolderDeleteRequest request, List<LogicalDocument> documents)
	{
		if (request.ExpectedDocuments is not { } expected)
			return false;

		HashSet<(DocumentKey Key, long Version)> versions = [.. expected.Select(identity => (identity.DocumentKey, identity.Version))];

		return documents.Exists(document => !versions.Contains((document.DocumentKey, document.Version)));
	}

	private DocumentFolderDeleteResult CreateDeleteAbortResult(
		DocumentFolderDeleteRequest request,
		string folderId,
		List<LogicalDocument> documents,
		AbortReason reason,
		string? conflictFilePath,
		Exception? exception
	)
	{
		return reason switch
		{
			AbortReason.Disposed => CreateFolderDeleteResult(request, DocumentFolderDeleteOutcome.Canceled, []),

			AbortReason.Canceled => CreateFolderDeleteResult(
				request,
				DocumentFolderDeleteOutcome.Canceled,
				CreateCancellationSnapshots(documents, folderId)
			),

			AbortReason.OperationInProgress => CreateFolderDeleteResult(
				request,
				DocumentFolderDeleteOutcome.OperationInProgress,
				CreateSnapshots(documents)
			),

			AbortReason.ExternalFileConflict => CreateFolderDeleteResult(
				request,
				outcome: DocumentFolderDeleteOutcome.ExternalFileConflict,
				snapshots: CreateSnapshotsUnderLock(documents),

				failure: new DocumentOperationFailure(
					DocumentOperationFailureCodes.ExternalFileConflict,
					$"The tracked descendant '{conflictFilePath}' changed before the folder deletion."
				)
			),

			_ => CreateFolderDeleteResult(
				request,
				outcome: DocumentFolderDeleteOutcome.DeleteFailed,
				snapshots: CreateSnapshotsUnderLock(documents),

				failure: DocumentOperationFailure.FromException(exception!, DocumentOperationFailureCodes.DeleteFailed)
			),
		};
	}

	// Owns the reservation/gate/registration skeleton shared by the folder rename and delete
	// operations. Each stop reason (cancellation, disposal, a held gate, a changed descendant, a
	// faulted step) maps through the plan, so no operation-specific result shape appears here.
	private async Task<TResult> RunAsync<TResult>(
		string folderId,
		string? destinationFolderId,
		Plan<TResult> plan,
		CancellationToken cancellationToken
	)
		where TResult : class
	{
		FolderOperationReservation folderOperation = new(folderId, destinationFolderId);
		List<LogicalDocument> documents = [];
		List<FileStamp> expectedStamps = [];
		List<Task> pendingReservations = [];
		List<SemaphoreSlim> acquiredGates = [];
		OperationLease? operation = null;

		lock (_syncRoot)
		{
			_operationGate.ThrowIfStopping();

			// While the reservation is active, an open for a path inside the subtree, or inside the destination of a rename, waits
			// for this operation instead of loading a file whose location is about to change or appear. A file rename or save-as
			// treats the subtree as a busy destination. The reservations collected here are awaited below, before the physical move
			// or delete.
			_tracker.BeginFolderOperation(folderOperation, pendingReservations);
		}

		try
		{
			_testHooks.FolderOperationBeforeLifetimeLink?.Invoke();

			// The operation is not registered until after its post-gate setup, so disposal can dispose
			// the lifetime while this branch starts. Linking it throws ObjectDisposedException,
			// which would map to Faulted; it reports Disposed so the outcome is Canceled instead.
			using CancellationTokenSource? linkedCancellation = _lifetime.CreateLinkedCancellationOrNull(cancellationToken);

			if (linkedCancellation is null)
				return plan.CreateAbortResult(documents, AbortReason.Disposed, null, null);

			linkedCancellation.Token.ThrowIfCancellationRequested();

			// In-flight loads and writes inside the subtree must resolve before the physical move or
			// delete: a load that finished after it could capture the vacated path as a new document,
			// and a write into the subtree would target a path the operation is about to vacate.
			if (pendingReservations.Count > 0)
				await Task.WhenAll(pendingReservations).WaitAsync(linkedCancellation.Token).ConfigureAwait(false);

			lock (_syncRoot)
			{
				// Disposal cancels the lifetime token while this operation waits above; the documents
				// are already released in that case, so the operation reports Canceled instead of
				// moving or deleting a folder the store has stopped tracking.
				if (_operationGate.IsStopping)
					return plan.CreateAbortResult(documents, AbortReason.Disposed, null, null);

				// The operation applies to the whole folder on disk, so every tracked document in the
				// subtree is validated against its tracked stamp and, for a move, rebound onto the destination.
				// The subtree is collected in URI order so failure and snapshot order stay deterministic. The folder reservation and
				// the awaited subtree reservations prove that no document can appear meanwhile.
				List<LogicalDocument> trackedDescendants = _tracker.CollectDescendants(folderId);

				foreach (LogicalDocument trackedDocument in trackedDescendants)
				{
					documents.Add(trackedDocument);
					expectedStamps.Add(trackedDocument.OnDiskStamp);
				}

				if (plan.Validate(documents, folderOperation) is { } validationResult)
					return validationResult;

				if (!TryAcquireGates(documents, acquiredGates))
				{
					ReleaseGates(acquiredGates);
					return plan.CreateAbortResult(documents, AbortReason.OperationInProgress, null, null);
				}

				try
				{
					_testHooks.FolderOperationPostGateSetup?.Invoke();
					plan.PostGateSetup?.Invoke(documents);
				}
				catch
				{
					// Ownership of the acquired gates transfers to the registration only below, so a
					// throwing setup would leave every descendant's gate held and wedge it with
					// OperationInProgress for the life of the store. Release the reservations the setup
					// published and then the gates, in the order every other exit follows; the original
					// failure still propagates.
					plan.ReleaseReservations?.Invoke();
					ReleaseGates(acquiredGates);

					throw;
				}

				operation = _operationGate.Admit(acquiredGates);
			}

			List<string> filePaths = [.. documents.Select(document => document.DocumentUri.GetFilePath())];

			(string FilePath, FileStamp Stamp)? changedDescendant = await _io.FindChangedDescendantStampAsync(
					filePaths,
					expectedStamps,
					linkedCancellation.Token
				)
				.ConfigureAwait(false);

			if (changedDescendant is { } conflict)
				return plan.CreateAbortResult(documents, AbortReason.ExternalFileConflict, conflict.FilePath, null);

			return await plan.RunAsync(documents, linkedCancellation).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return plan.CreateAbortResult(documents, AbortReason.Canceled, null, null);
		}
		catch (Exception exception)
		{
			return plan.CreateAbortResult(documents, AbortReason.Faulted, null, exception);
		}
		finally
		{
			// Each release runs even when an earlier one throws, because an operation registration or a folder reservation that stays
			// published would make a later open wait for the subtree and a later disposal wait for the operation forever.
			try
			{
				plan.ReleaseReservations?.Invoke();
			}
			finally
			{
				try
				{
					if (operation is not null)
						_operationGate.Complete(operation);
				}
				finally
				{
					_operationGate.CompleteFolderOperation(folderOperation);
				}
			}
		}
	}

	// The operation-specific steps of one folder operation, supplied to the shared runner. The
	// runner owns the reservation/gate/registration skeleton; the plan owns only what differs between
	// a rename and a delete.
	private sealed class Plan<TResult>
		where TResult : class
	{
		/// <summary>
		/// Validates the captured descendants under the state lock and before the disk gates are taken.
		/// </summary>
		/// <remarks>
		/// Receives the operation's own folder reservation, which a check
		/// against the other active folder operations excludes. Returns the result that stops the operation,
		/// or <see langword="null"/> to proceed.
		/// </remarks>
		internal required Func<List<LogicalDocument>, FolderOperationReservation, TResult?> Validate { get; init; }

		/// <summary>
		/// Runs under the state lock after the disk gates are acquired, to publish the operation's reservations.
		/// </summary>
		internal Action<List<LogicalDocument>>? PostGateSetup { get; init; }

		/// <summary>Runs the operation's file-system step and tracking update and returns its result.</summary>
		internal required Func<List<LogicalDocument>, CancellationTokenSource, Task<TResult>> RunAsync { get; init; }

		/// <summary>Builds the result for one of the runner's shared stop reasons.</summary>
		internal required Func<List<LogicalDocument>, AbortReason, string?, Exception?, TResult> CreateAbortResult { get; init; }

		/// <summary>
		/// Releases the operation-specific reservations before the operation completes and releases its gates.
		/// </summary>
		/// <remarks>
		/// A repeated call releases nothing more, because the skeleton calls it once for a throwing setup
		/// and once for every exit.
		/// </remarks>
		internal Action? ReleaseReservations { get; init; }
	}

	// A shared stop reason the folder runner maps through the operation's own result shape.
	private enum AbortReason
	{
		Disposed,
		Canceled,
		OperationInProgress,
		ExternalFileConflict,
		Faulted,
	}

	private async Task<DocumentFolderRenameResult> RunFolderRenameAsync(
		DocumentFolderRenameRequest request,
		string sourceFolderId,
		string destinationFolderId,
		List<DocumentUri> destinationUris,
		List<LogicalDocument> documents,
		CancellationTokenSource linkedCancellation
	)
	{
		var movedStamps = new FileStamp[documents.Count];
		string? leftoverPath = null;

		// A folder that does not exist holds only documents that have no file, so the documents are retargeted without a move, as a file
		// rename of such a document is, and the destination must be free as a file rename requires.
		if (
			documents.Count > 0
			&& documents.TrueForAll(static document => !document.OnDiskStamp.Exists)
			&& await IsMissingAsync(sourceFolderId, linkedCancellation.Token).ConfigureAwait(false)
		)
		{
			if (!await IsMissingAsync(destinationFolderId, linkedCancellation.Token).ConfigureAwait(false))
				return CreateFolderRenameResult(request, DocumentFolderRenameOutcome.DestinationExists, CreateSnapshotsUnderLock(documents));

			Array.Fill(movedStamps, FileStamp.Missing);
		}
		else
		{
			ReplacedItem? replaced = null;

			if (request.Overwrite)
			{
				(DocumentFolderRenameResult? refused, replaced) = await SetDestinationAsideAsync(
						request,
						documents,
						sourceFolderId,
						destinationFolderId,
						cancellationToken: linkedCancellation.Token
					)
					.ConfigureAwait(false);

				if (refused is not null)
					return refused;
			}

			// The file system receives the normalized folder ids, so a case-sensitive file system does not depend on the caller's
			// display spelling. This batch move passes both normalized ids, and a single rename passes its normalized destination
			// the same way. The result and the rebased snapshots still echo the caller-supplied paths.
			FileMoveResult move;

			try
			{
				move = await _fileSystem
					.MoveDirectoryAsync(
						sourcePath: sourceFolderId,
						destinationPath: destinationFolderId,
						identityPolicy: _identityPolicy,
						cancellationToken: linkedCancellation.Token
					)
					.ConfigureAwait(false);
			}
			catch when (replaced is not null)
			{
				// A move that throws and a put-back that fails leave the replaced folder aside, which the result has to name.
				DocumentOperationFailure? putBackFailure = await replaced.RestoreAsync().ConfigureAwait(false);

				if (putBackFailure is null)
					throw;

				return CreateFolderRenameResult(
					request,
					outcome: DocumentFolderRenameOutcome.MoveStateUnknown,
					snapshots: CreateSnapshotsUnderLock(documents),
					failure: putBackFailure
				);
			}

			if (move.Outcome != FileMoveOutcome.Moved)
			{
				DocumentOperationFailure? asideFailure = replaced is null
					? null
					: await replaced.SettleAfterFailedMoveAsync(move).ConfigureAwait(false);

				return CreateFolderRenameResult(
					request,

					outcome: asideFailure is null
						? DocumentOutcomeConversion.ToFolderRenameOutcome(move.Outcome)
						: DocumentFolderRenameOutcome.MoveStateUnknown,

					snapshots: CreateSnapshotsUnderLock(documents),
					failure: asideFailure ?? move.Failure
				);
			}

			leftoverPath = replaced is null ? null : await replaced.DiscardAsync().ConfigureAwait(false);

			// The move of a folder reports no stamp of the files, which a move across volumes writes anew.
			for (int index = 0; index < documents.Count; index++)
			{
				movedStamps[index] = await _io.ResolveMovedStampAsync(
						destinationUris[index].GetFilePath(),
						reportedStamp: null,
						expectedStamp: documents[index].OnDiskStamp,
						linkedCancellation.Token
					)
					.ConfigureAwait(false);
			}
		}

		lock (_syncRoot)
		{
			// The captured batch is complete: the folder reservation blocked new loads and writes
			// inside the subtree for the whole operation, and in-flight subtree reservations were
			// awaited before the physical move. The rebased set is prepared before tracking is
			// touched, so the identity update cannot fail midway and leave a partial rebase.
			Dictionary<DocumentUri, LogicalDocument> rebasedDocuments = new(_comparer);

			foreach (LogicalDocument trackedDocument in _tracker.Documents)
				rebasedDocuments[trackedDocument.DocumentUri] = trackedDocument;

			foreach (LogicalDocument document in documents)
				rebasedDocuments.Remove(document.DocumentUri);

			for (int index = 0; index < documents.Count; index++)
			{
				LogicalDocument document = documents[index];

				string destinationPath = Rebase(document.DocumentUri.GetFilePath(), sourceFolderId, request.DestinationFolderPath);

				document.Retarget(destinationUris[index], destinationPath, movedStamps[index]);
				rebasedDocuments[document.DocumentUri] = document;
			}

			_tracker.ReplaceDocuments(rebasedDocuments);

			return CreateFolderRenameResult(
				request,
				outcome: DocumentFolderRenameOutcome.Renamed,
				snapshots: CreateSnapshots(documents),
				leftoverPath: leftoverPath
			);
		}
	}

	// Sets the folder at the destination of a replacing rename aside, once the source proved to be a folder. Returns the result that
	// stops the rename, or the aside folder the move has to settle; both are null when nothing stands in the way.
	private async Task<(DocumentFolderRenameResult? Refused, ReplacedItem? Replaced)> SetDestinationAsideAsync(
		DocumentFolderRenameRequest request,
		List<LogicalDocument> documents,
		string sourceFolderId,
		string destinationFolderId,
		CancellationToken cancellationToken
	)
	{
		// A rename that only changes the case of the folder replaces nothing.
		if (_comparer.Equals(DocumentUri.FromLocalPath(sourceFolderId), DocumentUri.FromLocalPath(destinationFolderId)))
			return (null, null);

		// A source that is no folder is refused before the destination is touched, as the move would refuse it.
		FileStamp sourceStamp = await _fileSystem.CaptureStampAsync(sourceFolderId, cancellationToken).ConfigureAwait(false);

		if (!sourceStamp.IsDirectory)
		{
			DocumentFolderRenameResult missing = CreateFolderRenameResult(
				request,
				outcome: DocumentFolderRenameOutcome.MoveFailed,
				snapshots: CreateSnapshotsUnderLock(documents),
				failure: new DocumentOperationFailure(DocumentOperationFailureCodes.MoveFailed, "The source folder does not exist.")
			);

			return (missing, null);
		}

		FileStamp destinationStamp = await _fileSystem.CaptureStampAsync(destinationFolderId, cancellationToken).ConfigureAwait(false);

		// A destination that holds no folder is left to the move.
		if (!destinationStamp.IsDirectory)
			return (null, null);

		// A destination that contains the source or lies inside it is refused, because replacing it would take the source with it.
		if (
			_comparer.IsFolderOrDescendant(sourceFolderId, destinationFolderId) || _comparer.IsFolderOrDescendant(destinationFolderId, sourceFolderId)
		)
		{
			DocumentFolderRenameResult nested = CreateFolderRenameResult(
				request,
				DocumentFolderRenameOutcome.DestinationExists,
				CreateSnapshotsUnderLock(documents)
			);

			return (nested, null);
		}

		(ReplacedItem? replaced, FileMoveResult? failed) = await ReplacedItem
			.SetFolderAsideAsync(fileSystem: _fileSystem, identityPolicy: _identityPolicy, path: destinationFolderId, cancellationToken)
			.ConfigureAwait(false);

		if (failed is null)
			return (null, replaced);

		DocumentFolderRenameResult refused = CreateFolderRenameResult(
			request,

			outcome: failed.Outcome switch
			{
				FileMoveOutcome.ExternalFileConflict or FileMoveOutcome.DestinationExists => DocumentFolderRenameOutcome.DestinationExists,
				FileMoveOutcome.Canceled => DocumentFolderRenameOutcome.Canceled,
				FileMoveOutcome.MoveStateUnknown => DocumentFolderRenameOutcome.MoveStateUnknown,
				_ => DocumentFolderRenameOutcome.MoveFailed,
			},

			snapshots: CreateSnapshotsUnderLock(documents),
			failure: failed.Failure
		);

		return (refused, null);
	}

	// Whether nothing exists at the path, neither a file nor a folder.
	private async Task<bool> IsMissingAsync(string path, CancellationToken cancellationToken)
	{
		FileStamp stamp = await _fileSystem.CaptureStampAsync(path, cancellationToken).ConfigureAwait(false);
		return !stamp.Exists && !stamp.IsDirectory;
	}

	private async Task<DocumentFolderDeleteResult> RunFolderDeleteAsync(
		DocumentFolderDeleteRequest request,
		string folderId,
		List<LogicalDocument> documents,
		CancellationTokenSource linkedCancellation
	)
	{
		if (request.CheckPreconditionAsync is { } checkPreconditionAsync && !await checkPreconditionAsync(linkedCancellation.Token).ConfigureAwait(false))
		{
			return CreateFolderDeleteResult(
				request,
				outcome: DocumentFolderDeleteOutcome.ExternalFileConflict,
				snapshots: CreateSnapshotsUnderLock(documents),

				failure: new DocumentOperationFailure(
					DocumentOperationFailureCodes.ExternalFileConflict,
					$"The content of '{folderId}' changed before the folder deletion."
				)
			);
		}

		// The normalized folder id is handed to the file system, matching the file delete path.
		FileDeleteResult deletion = await _fileSystem.DeleteDirectoryAsync(folderId, linkedCancellation.Token).ConfigureAwait(false);

		if (deletion.Outcome != FileDeleteOutcome.Deleted)
		{
			return CreateFolderDeleteResult(
				request,
				outcome: DocumentOutcomeConversion.ToFolderDeleteOutcome(deletion.Outcome),
				snapshots: CreateSnapshotsUnderLock(documents),
				failure: deletion.Failure
			);
		}

		lock (_syncRoot)
		{
			// The captured batch is complete: the folder reservation blocked new loads and writes
			// inside the folder for the whole operation, and in-flight subtree reservations were
			// awaited before the physical delete.
			foreach (LogicalDocument document in documents)
				_tracker.RemoveDocument(document.DocumentUri);

			return CreateFolderDeleteResult(request, DocumentFolderDeleteOutcome.Deleted, CreateSnapshots(documents));
		}
	}

	private IReadOnlyList<DocumentSnapshot> CreateSnapshotsUnderLock(IEnumerable<LogicalDocument> documents)
	{
		lock (_syncRoot)
			return CreateSnapshots(documents);
	}

	private static void ReleaseGates(IEnumerable<SemaphoreSlim> gates)
	{
		foreach (SemaphoreSlim gate in gates.Reverse())
			gate.Release();
	}

	// Acquires every document's disk gate without waiting. On failure the caller releases the gates
	// recorded so far; both folder operations share the acquire-and-roll-back shape.
	private static bool TryAcquireGates(List<LogicalDocument> documents, List<SemaphoreSlim> acquiredGates)
	{
		foreach (LogicalDocument document in documents)
		{
			if (!document.DiskOperationGate.Wait(0, CancellationToken.None))
				return false;

			acquiredGates.Add(document.DiskOperationGate);
		}

		return true;
	}

	// A cancellation that arrived before the descendant capture reports the currently tracked
	// descendants, matching the pre-canceled path; a cancellation after the capture reports the
	// captured batch like the operation's own failure paths.
	private IReadOnlyList<DocumentSnapshot> CreateCancellationSnapshots(List<LogicalDocument> documents, string folderId)
	{
		lock (_syncRoot)
			return documents.Count > 0 ? CreateSnapshots(documents) : CreateSnapshots(_tracker.CollectDescendants(folderId));
	}
}
