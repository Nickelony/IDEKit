using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Holds the tracked document records by document URI, orders them by access, and evicts the idle ones oldest first.
/// </summary>
/// <remarks>
/// <para>
/// The set is not thread-safe by itself: every member requires the caller to hold the tracker's lock, and a debug
/// build asserts it. The key of an entry names the same document as its record, so removing a record by its own URI
/// always finds it.
/// </para>
/// <para>
/// Each access takes the next stamp of one counter, so a larger stamp always means a more recent access.
/// </para>
/// <para>
/// The set counts the idle records as they enter, leave and change their leases, so the lease changes of a tracked
/// record go through the set's lease members and the count stays exact. A trim that finds the count within its limit
/// reads no record.
/// </para>
/// </remarks>
internal sealed class TrackedDocumentSet(object syncRoot, DocumentIdentityPolicy identityPolicy)
{
	private readonly Dictionary<DocumentUri, TrackedDocumentState> _documents = new(identityPolicy.Comparer);
	private readonly DocumentUriComparer _comparer = identityPolicy.Comparer;

	private long _nextAccessStamp;
	private int _idleCount;

	/// <summary>The number of tracked records that hold neither an open lease nor a request lease.</summary>
	internal int IdleCount
	{
		get
		{
			AssertLockHeld();
			return _idleCount;
		}
	}

	/// <summary>Looks up the record of a document.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="state">Receives the record when the document is tracked.</param>
	/// <returns><see langword="true"/> when the document is tracked; otherwise, <see langword="false"/>.</returns>
	internal bool TryGet(DocumentUri documentUri, [NotNullWhen(true)] out TrackedDocumentState? state)
	{
		AssertLockHeld();
		return _documents.TryGetValue(documentUri, out state);
	}

	/// <summary>Determines whether a document is tracked.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns><see langword="true"/> when the document is tracked; otherwise, <see langword="false"/>.</returns>
	internal bool Contains(DocumentUri documentUri)
	{
		AssertLockHeld();
		return _documents.ContainsKey(documentUri);
	}

	/// <summary>Tracks a record under a URI, replacing the record that the URI held.</summary>
	/// <param name="documentUri">
	/// The URI of the document, which names the same document as <paramref name="state"/>.
	/// </param>
	/// <param name="state">The record to track.</param>
	internal void Set(DocumentUri documentUri, TrackedDocumentState state)
	{
		AssertLockHeld();

		if (_documents.TryGetValue(documentUri, out TrackedDocumentState? replaced) && replaced.Leases.IsIdle)
			_idleCount--;

		_documents[documentUri] = state;

		if (state.Leases.IsIdle)
			_idleCount++;
	}

	/// <summary>Stops tracking a document.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns><see langword="true"/> when the document was tracked; otherwise, <see langword="false"/>.</returns>
	internal bool Remove(DocumentUri documentUri)
	{
		AssertLockHeld();

		if (!_documents.Remove(documentUri, out TrackedDocumentState? removed))
			return false;

		if (removed.Leases.IsIdle)
			_idleCount--;

		return true;
	}

	/// <summary>Adds one open-document lease to a tracked record.</summary>
	/// <param name="state">The tracked record.</param>
	internal void AcquireOpenLease(TrackedDocumentState state) => ChangeLeases(state, static leases => leases.AcquireOpen());

	/// <summary>Adds one request lease to a tracked record.</summary>
	/// <param name="state">The tracked record.</param>
	internal void AcquireRequestLease(TrackedDocumentState state) => ChangeLeases(state, static leases => leases.AcquireRequest());

	/// <summary>Releases one open-document lease of a tracked record, if it holds one.</summary>
	/// <param name="state">The tracked record.</param>
	internal void ReleaseOpenLease(TrackedDocumentState state) => ChangeLeases(state, static leases => leases.ReleaseOpen());

	/// <summary>Releases one request lease of a tracked record, if it holds one.</summary>
	/// <param name="state">The tracked record.</param>
	internal void ReleaseRequestLease(TrackedDocumentState state) => ChangeLeases(state, static leases => leases.ReleaseRequest());

	/// <summary>Takes the next access stamp.</summary>
	/// <returns>A stamp larger than every stamp taken before.</returns>
	internal long NextAccessStamp()
	{
		AssertLockHeld();
		return ++_nextAccessStamp;
	}

	/// <summary>Returns snapshots of the records that are open on the server, ordered by document.</summary>
	/// <returns>The open-document snapshots in the order of the comparer of the document identity.</returns>
	/// <remarks>
	/// The result is a fresh list of freshly created snapshots, sorted by the comparer of the document identity
	/// for a deterministic fan-out order; a caller can neither observe nor mutate the set through it.
	/// </remarks>
	internal IReadOnlyList<MirroredDocumentSnapshot> GetOpenSnapshots()
	{
		AssertLockHeld();

		var documents = new List<MirroredDocumentSnapshot>();

		foreach (TrackedDocumentState state in _documents.Values)
		{
			if (state.IsOpen)
				documents.Add(state.CreateSnapshot());
		}

		documents.Sort((left, right) => _comparer.Compare(left.DocumentUri, right.DocumentUri));
		return documents;
	}

	/// <summary>Returns snapshots of the records that hold a lease and are not open on the server.</summary>
	/// <returns>The snapshots in the order of the comparer of the document identity.</returns>
	/// <remarks>
	/// After a restart marked every record closed, these are the records the replay still owes the server,
	/// under the URI each has now.
	/// </remarks>
	internal IReadOnlyList<MirroredDocumentSnapshot> GetSnapshotsAwaitingReopen()
	{
		AssertLockHeld();

		var documents = new List<MirroredDocumentSnapshot>();

		foreach (TrackedDocumentState state in _documents.Values)
		{
			if (!state.IsOpen && !state.Leases.IsIdle)
				documents.Add(state.CreateSnapshot());
		}

		documents.Sort((left, right) => _comparer.Compare(left.DocumentUri, right.DocumentUri));
		return documents;
	}

	/// <summary>
	/// Evicts the oldest idle records until at most <paramref name="maxCount"/> idle records remain tracked.
	/// </summary>
	/// <param name="maxCount">The maximum number of idle records to keep tracked.</param>
	/// <returns>
	/// The snapshots of the evicted records that were open on the server; an evicted record that was already closed
	/// has none.
	/// </returns>
	/// <remarks>
	/// Idle means the record has no open or request leases, so idle server-open records are also eligible.
	/// A record with a lease is never evicted, whatever its age.
	/// </remarks>
	internal IReadOnlyList<MirroredDocumentSnapshot> TrimIdle(int maxCount)
	{
		AssertLockHeld();
		AssertIdleCountMatchesRecords();

		if (_idleCount <= maxCount)
			return [];

		var candidates = new List<TrackedDocumentState>(_idleCount);

		foreach (TrackedDocumentState state in _documents.Values)
		{
			if (state.Leases.IsIdle)
				candidates.Add(state);
		}

		candidates.Sort(static (left, right) => left.LastAccessStamp.CompareTo(right.LastAccessStamp));

		int removeCount = candidates.Count - maxCount;
		var documentsToClose = new List<MirroredDocumentSnapshot>(removeCount);

		for (int i = 0; i < removeCount; i++)
		{
			TrackedDocumentState state = candidates[i];
			Remove(state.DocumentUri);

			if (state.IsOpen)
				documentsToClose.Add(state.CreateSnapshot());
		}

		return documentsToClose;
	}

	/// <summary>Marks every record as closed on the server before a restart.</summary>
	/// <returns>
	/// The snapshots of the records that still hold an open or a request lease, which the restart reopens.
	/// </returns>
	/// <remarks>
	/// A record that only a request lease holds is replayed too, because the request in flight may retry on the new
	/// connection and asks about the document.
	/// </remarks>
	internal IReadOnlyList<MirroredDocumentSnapshot> MarkAllClosedForRestart()
	{
		AssertLockHeld();

		var documentsToReopen = new List<MirroredDocumentSnapshot>();

		foreach (TrackedDocumentState state in _documents.Values)
		{
			state.MarkDocumentClosed();

			if (!state.Leases.IsIdle)
				documentsToReopen.Add(state.CreateSnapshot());
		}

		return documentsToReopen;
	}

	private void ChangeLeases(TrackedDocumentState state, Action<DocumentLeaseCounts> change)
	{
		AssertLockHeld();
		bool wasIdle = state.Leases.IsIdle;
		change(state.Leases);
		bool isIdle = state.Leases.IsIdle;

		if (wasIdle != isIdle)
			_idleCount += isIdle ? 1 : -1;
	}

	[Conditional("DEBUG")]
	private void AssertLockHeld() => Debug.Assert(Monitor.IsEntered(syncRoot), "The tracker lock must be held.");

	[Conditional("DEBUG")]
	private void AssertIdleCountMatchesRecords() =>
		Debug.Assert(_idleCount == _documents.Values.Count(static state => state.Leases.IsIdle), "The idle count must equal the idle records.");
}
