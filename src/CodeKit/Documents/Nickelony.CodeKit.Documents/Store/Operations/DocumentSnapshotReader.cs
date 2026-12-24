using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Answers the read-only questions about the tracked documents, each as a snapshot taken under the store lock.
/// </summary>
internal sealed class DocumentSnapshotReader
{
	private readonly object _syncRoot;
	private readonly DocumentTracker _tracker;
	private readonly OperationGate _operationGate;
	private readonly DocumentUriComparer _comparer;

	/// <param name="syncRoot">The store's lock, which orders the tracked documents.</param>
	/// <param name="tracker">The tracker of the documents.</param>
	/// <param name="operationGate">The gate that reports whether the store began stopping.</param>
	/// <param name="options">
	/// The document store options whose identity policy orders the snapshots and decides which documents lie
	/// under a folder.
	/// </param>
	internal DocumentSnapshotReader(object syncRoot, DocumentTracker tracker, OperationGate operationGate, DocumentStoreOptions options)
	{
		_syncRoot = syncRoot;
		_tracker = tracker;
		_operationGate = operationGate;
		_comparer = options.IdentityPolicy.Comparer;
	}

	/// <summary>Looks up the snapshot of the document tracked for a URI.</summary>
	/// <param name="documentUri">The document URI to look up; <see langword="null"/> finds no document.</param>
	/// <param name="snapshot">
	/// Receives the snapshot of the tracked document; <see langword="null"/> when none is tracked.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when a document is tracked for the URI; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal bool TryGetSnapshot(DocumentUri? documentUri, [NotNullWhen(true)] out DocumentSnapshot? snapshot)
	{
		// Disposal is checked before the argument so every member follows the documented
		// ObjectDisposedException contract for a disposed store, regardless of the supplied URI.
		_operationGate.EnsureNotStopping();

		if (documentUri is null)
		{
			snapshot = null;
			return false;
		}

		lock (_syncRoot)
		{
			_operationGate.ThrowIfStopping();

			if (_tracker.TryGetDocument(documentUri, out LogicalDocument? document))
			{
				snapshot = CreateSnapshot(document);
				return true;
			}
		}

		snapshot = null;
		return false;
	}

	/// <summary>Looks up the snapshot of a tracked document by its key.</summary>
	/// <param name="documentKey">The key of the document.</param>
	/// <param name="snapshot">
	/// Receives the snapshot of the tracked document; <see langword="null"/> when it is not tracked.
	/// </param>
	/// <returns><see langword="true"/> when the document is tracked; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal bool TryGetSnapshot(DocumentKey documentKey, [NotNullWhen(true)] out DocumentSnapshot? snapshot)
	{
		lock (_syncRoot)
		{
			_operationGate.ThrowIfStopping();

			snapshot = _tracker.TryGetDocument(documentKey, out LogicalDocument? document) ? CreateSnapshot(document) : null;
			return snapshot is not null;
		}
	}

	/// <summary>Collects the snapshots of every tracked document.</summary>
	/// <returns>The snapshots sorted by URI under the identity policy.</returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal IReadOnlyList<DocumentSnapshot> GetSnapshots()
	{
		List<DocumentSnapshot> snapshots = [];

		lock (_syncRoot)
		{
			_operationGate.ThrowIfStopping();

			foreach (LogicalDocument document in _tracker.Documents)
				snapshots.Add(CreateSnapshot(document));
		}

		snapshots.Sort((left, right) => _comparer.Compare(left.DocumentUri, right.DocumentUri));
		return snapshots;
	}

	/// <summary>Collects the snapshots of the documents at a folder path and below it.</summary>
	/// <param name="folderPath">The folder path, in the caller's spelling.</param>
	/// <returns>
	/// The snapshots sorted by URI under the identity policy; empty for a blank path or one that cannot be normalized.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal IReadOnlyList<DocumentSnapshot> GetSnapshotsUnderFolder(string? folderPath)
	{
		_operationGate.EnsureNotStopping();

		// Null and blank folder paths follow the same convention as the other path-accepting
		// members: they are treated as invalid input and return no snapshots instead of throwing.
		if (string.IsNullOrWhiteSpace(folderPath))
			return [];

		if (!LocalPath.TryNormalize(folderPath, out string normalizedFolderPath))
			return [];

		// One pass under the lock avoids the intermediate buffers of a LINQ chain, and the sort runs after the lock is released
		// because it reads no store state. A document whose path is the folder path itself is included, because a subtree rename
		// or delete reaches it, which matches DocumentTracker.CollectDescendants and the folder reservation.
		List<DocumentSnapshot> snapshots = [];

		lock (_syncRoot)
		{
			_operationGate.ThrowIfStopping();

			foreach (LogicalDocument document in _tracker.Documents)
			{
				if (document.DocumentUri.LocalPath is { } path && _comparer.IsFolderOrDescendant(path, normalizedFolderPath))
					snapshots.Add(CreateSnapshot(document));
			}
		}

		snapshots.Sort((left, right) => _comparer.Compare(left.DocumentUri, right.DocumentUri));
		return snapshots;
	}
}
