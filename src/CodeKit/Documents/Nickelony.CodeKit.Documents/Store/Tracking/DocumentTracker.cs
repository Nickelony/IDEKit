using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Holds the tracked documents of a store and the reservations that keep an in-flight open, move, delete or directory
/// operation exclusive against them.
/// </summary>
/// <remarks>
/// <para>
/// Whether a document is free reads the document table together with the open, destination and directory reservations,
/// so one type owns the table and every reservation kind. A delete reservation is keyed by document, not by path,
/// and answers whether a tracked document can take another operation. The type has no lock of its own: the store passes
/// the lock that orders its other state, every member requires the caller to hold it, and a debug build asserts that.
/// </para>
/// <para>
/// A member that removes a reservation releases its completion task, so a waiter that resumes finds the state
/// after the operation.
/// </para>
/// </remarks>
internal sealed class DocumentTracker
{
	private readonly object _syncRoot;
	private readonly DocumentUriComparer _comparer;
	private readonly Dictionary<DocumentUri, LogicalDocument> _documents;
	private readonly Dictionary<DocumentUri, OpenReservation> _openReservations;
	private readonly Dictionary<DocumentUri, DestinationReservation> _destinationReservations;
	private readonly Dictionary<LogicalDocument, DeleteReservation> _deleteReservations = [];
	private readonly List<DirectoryOperationReservation> _directoryOperations = [];

	/// <param name="syncRoot">The store's lock, held by the caller of every member.</param>
	/// <param name="options">
	/// The document store options whose identity policy keys the document and reservation tables.
	/// </param>
	internal DocumentTracker(object syncRoot, DocumentStoreOptions options)
	{
		DocumentUriComparer comparer = options.DocumentIdentity.Comparer;

		_syncRoot = syncRoot;
		_comparer = comparer;
		_documents = new Dictionary<DocumentUri, LogicalDocument>(comparer);
		_openReservations = new Dictionary<DocumentUri, OpenReservation>(comparer);
		_destinationReservations = new Dictionary<DocumentUri, DestinationReservation>(comparer);
	}

	/// <summary>The tracked documents, in no particular order.</summary>
	internal Dictionary<DocumentUri, LogicalDocument>.ValueCollection Documents
	{
		get
		{
			AssertLockHeld();
			return _documents.Values;
		}
	}

	/// <summary>Looks up the tracked document of a URI.</summary>
	/// <param name="documentUri">The document URI.</param>
	/// <param name="document">Receives the tracked document.</param>
	/// <returns><see langword="true"/> when the URI is tracked; otherwise, <see langword="false"/>.</returns>
	internal bool TryGetDocument(DocumentUri documentUri, [NotNullWhen(true)] out LogicalDocument? document)
	{
		AssertLockHeld();
		return _documents.TryGetValue(documentUri, out document);
	}

	/// <summary>Starts tracking a document under a URI.</summary>
	/// <param name="documentUri">The document URI.</param>
	/// <param name="document">The document to track.</param>
	/// <exception cref="ArgumentException">The URI is already tracked.</exception>
	internal void AddDocument(DocumentUri documentUri, LogicalDocument document)
	{
		AssertLockHeld();
		_documents.Add(documentUri, document);
	}

	/// <summary>Stops tracking the document of a URI.</summary>
	/// <param name="documentUri">The document URI.</param>
	internal void RemoveDocument(DocumentUri documentUri)
	{
		AssertLockHeld();
		_documents.Remove(documentUri);
	}

	/// <summary>Replaces the whole document table.</summary>
	/// <param name="documents">The documents to track, keyed by their new URIs.</param>
	/// <remarks>
	/// A directory rename rebinds every document of a subtree at once, so the table never holds a half-renamed subtree.
	/// </remarks>
	internal void ReplaceDocuments(Dictionary<DocumentUri, LogicalDocument> documents)
	{
		AssertLockHeld();

		_documents.Clear();

		foreach (KeyValuePair<DocumentUri, LogicalDocument> entry in documents)
			_documents.Add(entry.Key, entry.Value);
	}

	/// <summary>Collects the tracked documents inside a directory subtree in deterministic URI order.</summary>
	/// <param name="directoryId">The normalized directory path.</param>
	/// <returns>The documents at the directory path and below it, sorted by URI under the identity policy.</returns>
	/// <remarks>
	/// The directory path itself and its descendants are included, matching the coverage the directory
	/// reservation provides.
	/// </remarks>
	internal List<LogicalDocument> CollectDescendants(string directoryId)
	{
		AssertLockHeld();

		List<LogicalDocument> descendants = [];

		foreach (LogicalDocument document in _documents.Values)
		{
			if (document.DocumentUri.LocalPath is { } path && _comparer.IsDirectoryOrDescendant(path, directoryId))
				descendants.Add(document);
		}

		descendants.Sort((left, right) => _comparer.Compare(left.DocumentUri, right.DocumentUri));
		return descendants;
	}

	/// <summary>Finds the open reservation of a URI.</summary>
	/// <param name="documentUri">The document URI.</param>
	/// <param name="reservation">Receives the reservation of the open that loads the document.</param>
	/// <returns><see langword="true"/> when an open holds the document; otherwise, <see langword="false"/>.</returns>
	internal bool TryGetOpenReservation(DocumentUri documentUri, [NotNullWhen(true)] out OpenReservation? reservation)
	{
		AssertLockHeld();
		return _openReservations.TryGetValue(documentUri, out reservation);
	}

	/// <summary>Finds the destination reservation of a URI.</summary>
	/// <param name="documentUri">The document URI.</param>
	/// <param name="reservation">Receives the reservation of the move or save-as that targets the document.</param>
	/// <returns>
	/// <see langword="true"/> when a move or save-as targets the document; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool TryGetDestinationReservation(DocumentUri documentUri, [NotNullWhen(true)] out DestinationReservation? reservation)
	{
		AssertLockHeld();
		return _destinationReservations.TryGetValue(documentUri, out reservation);
	}

	/// <summary>Reserves a document for the open that loads it.</summary>
	/// <param name="documentUri">The document URI.</param>
	/// <returns>The reservation the loading open completes.</returns>
	/// <exception cref="ArgumentException">An open already reserves the document.</exception>
	internal OpenReservation ReserveOpen(DocumentUri documentUri)
	{
		AssertLockHeld();

		OpenReservation reservation = new();
		_openReservations.Add(documentUri, reservation);

		return reservation;
	}

	/// <summary>Reserves a document as the destination of a move or save-as.</summary>
	/// <param name="destinationUri">The destination URI.</param>
	/// <returns>The reservation the operation completes.</returns>
	/// <exception cref="ArgumentException">A move or save-as already reserves the document.</exception>
	internal DestinationReservation ReserveDestination(DocumentUri destinationUri)
	{
		AssertLockHeld();

		DestinationReservation reservation = new(destinationUri);
		_destinationReservations.Add(destinationUri, reservation);

		return reservation;
	}

	/// <summary>Reserves a document for the delete that is about to remove it.</summary>
	/// <param name="document">The tracked document.</param>
	/// <returns>The reservation the delete completes.</returns>
	/// <exception cref="ArgumentException">A delete already reserves the document.</exception>
	internal DeleteReservation ReserveDelete(LogicalDocument document)
	{
		AssertLockHeld();

		DeleteReservation reservation = new();
		_deleteReservations.Add(document, reservation);

		return reservation;
	}

	/// <summary>Finds the delete reservation of a document.</summary>
	/// <param name="document">The tracked document.</param>
	/// <param name="reservation">Receives the reservation of the delete in flight.</param>
	/// <returns>
	/// <see langword="true"/> when a delete is in flight for the document; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool TryGetDeleteReservation(LogicalDocument document, [NotNullWhen(true)] out DeleteReservation? reservation)
	{
		AssertLockHeld();
		return _deleteReservations.TryGetValue(document, out reservation);
	}

	/// <summary>Reports whether a delete is in flight for a document.</summary>
	/// <param name="document">The tracked document.</param>
	/// <returns>
	/// <see langword="true"/> when a delete reserves the document; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool IsDeleteActive(LogicalDocument document)
	{
		AssertLockHeld();
		return _deleteReservations.ContainsKey(document);
	}

	/// <summary>Reports whether an open loads the document or a move or save-as targets it.</summary>
	/// <param name="documentUri">The document URI.</param>
	/// <returns>
	/// <see langword="true"/> when either reservation holds the document; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// An open that already holds a reservation for a path would add its document while a directory move runs,
	/// so the move treats the path as busy.
	/// </remarks>
	internal bool HasOpenOrDestinationReservation(DocumentUri documentUri)
	{
		AssertLockHeld();
		return _destinationReservations.ContainsKey(documentUri) || _openReservations.ContainsKey(documentUri);
	}

	/// <summary>
	/// Reports whether a reservation or a directory operation keeps a document from receiving a move or save-as now.
	/// </summary>
	/// <param name="destinationUri">The destination URI.</param>
	/// <param name="except">
	/// A directory operation the check ignores, which is the caller's own when it is a directory operation.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the document is reserved, or lies inside a directory whose rename or recursive
	/// delete is in flight; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// A tracked document at the URI is a different outcome, so the caller checks the document table itself.
	/// </remarks>
	internal bool IsDestinationUnavailable(DocumentUri destinationUri, DirectoryOperationReservation? except = null)
	{
		AssertLockHeld();
		return HasOpenOrDestinationReservation(destinationUri) || FindDirectoryOperationUnder(destinationUri.LocalPath, except) is not null;
	}

	/// <summary>Returns the active directory operation whose source subtree contains a path.</summary>
	/// <param name="normalizedPath">
	/// The normalized local path, or <see langword="null"/> for a document that has none.
	/// </param>
	/// <param name="except">
	/// A directory operation the search skips, which is the caller's own when it is a directory operation.
	/// </param>
	/// <returns>
	/// The covering reservation, or <see langword="null"/> when no rename or recursive delete covers the path.
	/// </returns>
	/// <remarks>
	/// The directory path and its descendants are covered, so an open or a move that targets the exact directory path
	/// is parked behind the in-flight operation instead of proceeding against a location about to change.
	/// </remarks>
	internal DirectoryOperationReservation? FindDirectoryOperationUnder(string? normalizedPath, DirectoryOperationReservation? except = null)
	{
		AssertLockHeld();

		if (normalizedPath is null)
			return null;

		foreach (DirectoryOperationReservation directoryOperation in _directoryOperations)
		{
			if (ReferenceEquals(directoryOperation, except))
				continue;

			if (Covers(directoryOperation, normalizedPath))
				return directoryOperation;
		}

		return null;
	}

	/// <summary>Publishes a directory operation and collects the reservations that cover its source subtree.</summary>
	/// <param name="reservation">The directory operation.</param>
	/// <param name="pendingReservations">
	/// Receives the completion tasks of the opens that load a path in the subtree and of the moves or save-as
	/// operations that write into it.
	/// </param>
	/// <remarks>
	/// The directory operation awaits the collected tasks outside the lock before its physical move or delete,
	/// so no load captures a file whose location is about to change and no write lands in a vacated subtree.
	/// Publishing and collecting are one step: an open that arrives afterwards is parked behind the operation,
	/// and a file rename or save-as into the subtree is rejected as busy, so neither needs collecting.
	/// </remarks>
	internal void BeginDirectoryOperation(DirectoryOperationReservation reservation, List<Task> pendingReservations)
	{
		AssertLockHeld();

		_directoryOperations.Add(reservation);

		string directoryId = reservation.DirectoryId;

		foreach (KeyValuePair<DocumentUri, OpenReservation> entry in _openReservations)
		{
			if (entry.Key.LocalPath is { } path && _comparer.IsDirectoryOrDescendant(path, directoryId))
				pendingReservations.Add(entry.Value.Completion.Task);
		}

		foreach (KeyValuePair<DocumentUri, DestinationReservation> entry in _destinationReservations)
		{
			if (entry.Key.LocalPath is { } path && _comparer.IsDirectoryOrDescendant(path, directoryId))
				pendingReservations.Add(entry.Value.Completion.Task);
		}
	}

	/// <summary>
	/// Reports whether an open loads a path or a move or save-as targets one inside a directory subtree.
	/// </summary>
	/// <param name="directoryId">The normalized directory path.</param>
	/// <returns>
	/// <see langword="true"/> when a reservation holds the directory path
	/// or a path below it; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// A directory rename refuses a destination subtree that holds one, because the load or the write would land
	/// while the move brings files there.
	/// </remarks>
	internal bool HasOpenOrDestinationReservationUnder(string directoryId)
	{
		AssertLockHeld();

		foreach (DocumentUri documentUri in _openReservations.Keys.Concat(_destinationReservations.Keys))
		{
			if (documentUri.LocalPath is { } path && _comparer.IsDirectoryOrDescendant(path, directoryId))
				return true;
		}

		return false;
	}

	/// <summary>Removes an open reservation and releases the opens that wait on it.</summary>
	/// <param name="documentUri">The document URI.</param>
	/// <param name="reservation">The reservation the open held.</param>
	/// <param name="result">The result the waiting opens observe.</param>
	/// <remarks>
	/// A newer reservation for the same document stays registered.
	/// </remarks>
	internal void CompleteOpenReservation(DocumentUri documentUri, OpenReservation reservation, DocumentOpenResult result)
	{
		AssertLockHeld();

		if (_openReservations.TryGetValue(documentUri, out OpenReservation? current) && ReferenceEquals(current, reservation))
			_openReservations.Remove(documentUri);

		reservation.Completion.TrySetResult(result);
	}

	/// <summary>Removes a destination reservation and releases the operations that wait on it.</summary>
	/// <param name="reservation">The reservation the move or save-as held.</param>
	/// <remarks>
	/// A newer reservation for the same document stays registered and keeps its waiters.
	/// </remarks>
	internal void CompleteDestinationReservation(DestinationReservation reservation)
	{
		AssertLockHeld();

		if (
			_destinationReservations.TryGetValue(reservation.DestinationUri, out DestinationReservation? current)
			&& ReferenceEquals(current, reservation)
		)
		{
			_destinationReservations.Remove(reservation.DestinationUri);
			reservation.Completion.TrySetResult();
		}
	}

	/// <summary>Removes the delete reservation of a document and releases the opens that wait on it.</summary>
	/// <param name="document">The document the delete reserved.</param>
	/// <remarks>
	/// Nothing happens when the document holds no reservation, so a caller that cannot tell whether its delete
	/// got that far completes it unconditionally. The reservation is removed before its completion task is released,
	/// and the task completes once.
	/// </remarks>
	internal void CompleteDelete(LogicalDocument document)
	{
		AssertLockHeld();

		if (_deleteReservations.Remove(document, out DeleteReservation? reservation))
			reservation.Completion.TrySetResult();
	}

	/// <summary>Removes a directory operation and releases the opens that wait on it.</summary>
	/// <param name="reservation">The reservation the directory operation held.</param>
	/// <remarks>
	/// The reservation is removed before its completion task is released, so a resumed waiter re-evaluates the state
	/// after the operation.
	/// </remarks>
	internal void CompleteDirectoryOperation(DirectoryOperationReservation reservation)
	{
		AssertLockHeld();

		_directoryOperations.Remove(reservation);
		reservation.Completion.TrySetResult();
	}

	/// <summary>Returns the completion tasks of the opens in flight.</summary>
	/// <returns>A snapshot of the tasks, which disposal awaits.</returns>
	internal Task[] GetOpenReservationTasks()
	{
		AssertLockHeld();

		var tasks = new Task[_openReservations.Count];
		int index = 0;

		foreach (OpenReservation reservation in _openReservations.Values)
			tasks[index++] = reservation.Completion.Task;

		return tasks;
	}

	/// <summary>
	/// Disposes the disk gate of every tracked document and drops the documents and the open,
	/// destination and delete reservations.
	/// </summary>
	/// <remarks>
	/// Disposal calls this once every captured reservation and operation has completed, so no caller
	/// can still acquire a gate. A document that left tracking keeps its undisposed gate, because a removal-time
	/// dispose could race a late release still in flight. The directory reservations stay, because their operations
	/// remove them when they complete, which can be after this call.
	/// </remarks>
	internal void ClearAfterDisposal()
	{
		AssertLockHeld();

		foreach (LogicalDocument document in _documents.Values)
			document.DiskOperationGate.Dispose();

		_documents.Clear();
		_openReservations.Clear();
		_destinationReservations.Clear();
		_deleteReservations.Clear();
	}

	// A rename covers its destination subtree as well, because a load of a path there that finishes after the move would track a missing
	// file where the move brought one.
	private bool Covers(DirectoryOperationReservation directoryOperation, string normalizedPath)
	{
		if (_comparer.IsDirectoryOrDescendant(normalizedPath, directoryOperation.DirectoryId))
			return true;

		return directoryOperation.DestinationDirectoryId is { } destinationDirectoryId
			&& _comparer.IsDirectoryOrDescendant(normalizedPath, destinationDirectoryId);
	}

	[Conditional("DEBUG")]
	private void AssertLockHeld() => Debug.Assert(Monitor.IsEntered(_syncRoot), "The caller must hold the store's lock.");
}
