using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>Answers the read-only questions about the tracked documents, each as a snapshot taken under the store lock.</summary>
internal sealed class DocumentSnapshotReader
{
	private readonly object _syncRoot;
	private readonly DocumentTracker _tracker;
	private readonly OperationGate _operationGate;
	private readonly LocalPathComparisonPolicy _pathComparison;
	private readonly DocumentUriComparer _comparer;

	/// <param name="syncRoot">The store's lock, which orders the tracked documents.</param>
	/// <param name="tracker">The tracker of the documents.</param>
	/// <param name="operationGate">The gate that reports whether the store began stopping.</param>
	/// <param name="options">
	/// The document store options whose identity policy orders the snapshots and decides which documents lie under a directory.
	/// </param>
	internal DocumentSnapshotReader(object syncRoot, DocumentTracker tracker, OperationGate operationGate, DocumentStoreOptions options)
	{
		_syncRoot = syncRoot;
		_tracker = tracker;
		_operationGate = operationGate;
		_pathComparison = options.DocumentIdentity.FileDefault;
		_comparer = options.DocumentIdentity.Comparer;
	}

	/// <summary>Looks up the snapshot of the document tracked for a URI.</summary>
	/// <param name="documentUri">The document URI.</param>
	/// <param name="snapshot">Receives the snapshot of the tracked document.</param>
	/// <returns><see langword="true"/> when a document is tracked for the URI; otherwise, <see langword="false"/>.</returns>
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

	/// <summary>Collects the snapshots of the documents at a directory path and below it.</summary>
	/// <param name="directoryPath">The directory path, in the caller's spelling.</param>
	/// <returns>The snapshots sorted by URI under the identity policy; empty for a blank or unnormalizable path.</returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal IReadOnlyList<DocumentSnapshot> GetSnapshotsUnderDirectory(string? directoryPath)
	{
		_operationGate.EnsureNotStopping();

		// Null and blank directory paths follow the same convention as the other path-accepting
		// members: they are treated as invalid input and return no snapshots instead of throwing.
		if (string.IsNullOrWhiteSpace(directoryPath))
			return [];

		if (!LocalPath.TryNormalize(directoryPath, out string normalizedDirectoryPath))
			return [];

		// One pass under the lock avoids the LINQ buffers of a filter-order-project chain; the sort
		// runs after the lock is released because it reads no store state. A document at the exact
		// directory id is included - a subtree rename or delete reaches it - matching
		// DocumentTracker.CollectDescendants and the directory reservation.
		List<DocumentSnapshot> snapshots = [];

		lock (_syncRoot)
		{
			_operationGate.ThrowIfStopping();

			foreach (LogicalDocument document in _tracker.Documents)
			{
				if (LocalPath.IsDirectoryOrDescendant(document.FilePath, normalizedDirectoryPath, _pathComparison))
					snapshots.Add(CreateSnapshot(document));
			}
		}

		snapshots.Sort((left, right) => _comparer.Compare(left.DocumentUri, right.DocumentUri));
		return snapshots;
	}
}
