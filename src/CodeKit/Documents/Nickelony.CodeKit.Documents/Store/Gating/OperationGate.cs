using Nickelony.Toolkit.AsyncCoordination.Teardown;
using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Admits operations on tracked documents under the store's lock, holding each one until it completes.
/// </summary>
/// <remarks>
/// <para>
/// The store passes the lock that orders its other state. <see cref="Begin"/> takes the lock and keeps it from the stop
/// check to the registration, so an operation is admitted only while the store is not stopping. A stop that begins
/// afterwards waits for every registered operation.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A request that fails validation holds nothing: the document's disk gate is taken, and the operation registered,
/// only after every check passed.
/// </description>
/// </item>
/// <item>
/// <description>
/// Every admitted operation holds the gate, because a file operation on the document, a stamp capture included,
/// must not interleave with another.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="Admit"/> requires the caller to hold the lock, and the stop gate throws
/// <see cref="InvalidOperationException"/> when the caller does not.
/// </description>
/// </item>
/// <item>
/// <description>
/// The completion members take the lock themselves, release what the operation held, and complete the waiter task last,
/// so a waiter that resumes finds the state after the operation.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class OperationGate
{
	private readonly object _syncRoot;
	private readonly DocumentTracker _tracker;
	private readonly StopGate<OperationLease> _stopGate;
	private readonly object _owner;

	/// <param name="syncRoot">The store's lock, which also orders the stop gate and the tracker.</param>
	/// <param name="tracker">The tracker of the documents and the reservations.</param>
	/// <param name="stopGate">The store's stop gate, which tracks the admitted operations.</param>
	/// <param name="owner">The store, named by the exception that rejects an operation after a stop began.</param>
	internal OperationGate(object syncRoot, DocumentTracker tracker, StopGate<OperationLease> stopGate, object owner)
	{
		_syncRoot = syncRoot;
		_tracker = tracker;
		_stopGate = stopGate;
		_owner = owner;
	}

	/// <summary>
	/// Validates a request against the tracked document, then takes the document's disk gate and registers
	/// the operation.
	/// </summary>
	/// <param name="identity">The document instance and version the request was made against.</param>
	/// <param name="captureSnapshot">Whether to capture the document's snapshot under the lock for the caller.</param>
	/// <param name="preGateCheck">
	/// A check that stops the operation before the gate is taken, such as a rename to the document's own path.
	/// </param>
	/// <param name="postGateSetup">
	/// Runs under the lock once the gate is held, to publish the operation's reservation.
	/// </param>
	/// <param name="requiresFile">
	/// Whether the operation needs the document's file, so a document
	/// that has none, such as an untitled one, stops it before the pre-gate check.
	/// </param>
	/// <returns>
	/// The begun operation, or the outcome that refused it, with a snapshot of the state that failed validation
	/// unless the document was not found.
	/// </returns>
	/// <exception cref="ArgumentNullException">The identity names no document URI.</exception>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	/// <remarks>
	/// A setup that throws releases the gate and completes the document's delete reservation
	/// before the exception propagates.
	/// </remarks>
	internal OperationBeginResult Begin(
		DocumentRequestIdentity identity,
		bool captureSnapshot,
		Func<LogicalDocument, OperationPreGateOutcome>? preGateCheck = null,
		Action<LogicalDocument>? postGateSetup = null,
		bool requiresFile = false
	)
	{
		// A null URI must not reach the dictionary lookup, which would throw an exception that names the parameter "key", a
		// misleading name for the caller. Request URIs come from a snapshot, so a null one is a caller error.
		if (identity.DocumentUri is null)
			throw new ArgumentNullException(nameof(identity), "The identity names no document URI.");

		lock (_syncRoot)
		{
			_stopGate.ThrowIfStopping(_owner);

			if (!_tracker.TryGetDocument(identity.DocumentUri, out LogicalDocument? document))
				return OperationBeginResult.NotFound();

			if (document.DocumentKey != identity.DocumentKey)
				return OperationBeginResult.Rejected(OperationBeginOutcome.StaleDocumentInstance, document, CreateSnapshot(document));

			if (document.Version != identity.Version)
				return OperationBeginResult.Rejected(OperationBeginOutcome.StaleDocument, document, CreateSnapshot(document));

			if (requiresFile && !document.DocumentUri.IsFile)
				return OperationBeginResult.StoppedBeforeGate(OperationPreGateOutcome.NotOnDisk, document, CreateSnapshot(document));

			if (preGateCheck is not null)
			{
				OperationPreGateOutcome preGateOutcome = preGateCheck(document);

				if (preGateOutcome != OperationPreGateOutcome.Proceed)
					return OperationBeginResult.StoppedBeforeGate(preGateOutcome, document, CreateSnapshot(document));
			}

			DocumentSnapshot? capturedSnapshot = captureSnapshot ? CreateSnapshot(document) : null;

			// The gate admits one operation per document. A delete in flight holds the gate from its admission to its completion, so the
			// gate alone refuses every operation that arrives meanwhile.
			if (!document.DiskOperationGate.Wait(0, CancellationToken.None))
				return OperationBeginResult.Rejected(OperationBeginOutcome.OperationInProgress, document, CreateSnapshot(document));

			try
			{
				postGateSetup?.Invoke(document);
			}
			catch
			{
				// A throwing setup must not leave the acquired gate held, and a delete reservation must not stay behind. CompleteDelete
				// removes a reservation only when a delete holds one, so it also serves a setup that is not a delete. The original
				// failure still propagates.
				_tracker.CompleteDelete(document);
				document.DiskOperationGate.Release();

				throw;
			}

			OperationLease operation = new(document.DiskOperationGate);
			_stopGate.Admit(operation, _owner);

			return OperationBeginResult.Gated(document, capturedSnapshot, operation);
		}
	}

	/// <summary>Whether the store began stopping; the caller holds the store's lock.</summary>
	internal bool IsStopping => _stopGate.IsStopping;

	/// <summary>Throws when the store began stopping; the caller holds the store's lock.</summary>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal void ThrowIfStopping() => _stopGate.ThrowIfStopping(_owner);

	/// <summary>Throws when the store began stopping; takes the store's lock for the check.</summary>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal void EnsureNotStopping()
	{
		lock (_syncRoot)
			ThrowIfStopping();
	}

	/// <summary>Registers an operation that holds the given disk gates, which its completion releases.</summary>
	/// <param name="gates">
	/// The gates the caller acquired for the operation; empty for an operation that holds none.
	/// </param>
	/// <returns>The registration the operation completes.</returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	/// <remarks>
	/// The caller holds the store's lock. A caller that already acquired a resource for the operation checks for a stop
	/// earlier in the same critical section, because a throw here would leave the resource held.
	/// </remarks>
	internal OperationLease Admit(IReadOnlyList<SemaphoreSlim> gates)
	{
		OperationLease operation = new(gates);

		_stopGate.Admit(operation, _owner);

		return operation;
	}

	/// <summary>
	/// Releases an admitted operation: its disk gates, its place in the stop gate and its waiter task.
	/// </summary>
	/// <param name="operation">The registration the operation received.</param>
	internal void Complete(OperationLease operation)
	{
		lock (_syncRoot)
		{
			_stopGate.Complete(operation);
			operation.Complete();
		}
	}

	/// <summary>Releases a destination reservation and the operations that wait on it.</summary>
	/// <param name="reservation">The reservation the move or save-as held.</param>
	internal void CompleteDestinationReservation(DestinationReservation reservation)
	{
		lock (_syncRoot)
			_tracker.CompleteDestinationReservation(reservation);
	}

	/// <summary>Releases a folder operation's reservation and the opens that wait on it.</summary>
	/// <param name="reservation">The reservation the folder operation held.</param>
	internal void CompleteFolderOperation(FolderOperationReservation reservation)
	{
		lock (_syncRoot)
			_tracker.CompleteFolderOperation(reservation);
	}

	/// <summary>Releases the delete reservation of a document and the opens that wait on it.</summary>
	/// <param name="document">The document the delete reserved.</param>
	internal void CompleteDelete(LogicalDocument document)
	{
		lock (_syncRoot)
			_tracker.CompleteDelete(document);
	}
}
