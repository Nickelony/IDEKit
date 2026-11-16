namespace Nickelony.Lsp.Provider;

/// <summary>
/// Remembers the documents whose skipped update still owes a retry, so a call that must reach the server
/// after that update waits for the retry instead of overtaking it.
/// </summary>
/// <remarks>
/// A skipped update completes its call-order reservation before it runs, so a later call has already joined
/// the document's lane when the skip is known. The update records its owed retry from inside the lane,
/// before the lane moves on, and settles it once the retry ends.
/// </remarks>
internal sealed class OwedRetryTracker(IEqualityComparer<DocumentUri> comparer)
{
	private readonly object _gate = new();
	private readonly Dictionary<DocumentUri, Entry> _entries = new(comparer);

	/// <summary>Returns the task that completes when every retry owed for a document has ended.</summary>
	/// <param name="documentUri">The document.</param>
	/// <returns>The task, or <see langword="null"/> when no retry is owed.</returns>
	internal Task? PendingFor(DocumentUri documentUri)
	{
		lock (_gate)
			return _entries.TryGetValue(documentUri, out Entry? entry) ? entry.Settled.Task : null;
	}

	/// <summary>
	/// Records that the update of a call owes a retry for a document; a lease records it at most once.
	/// </summary>
	internal void Owe(DocumentUri documentUri, RetryLease lease)
	{
		lock (_gate)
		{
			if (lease.IsOwed)
				return;

			lease.IsOwed = true;

			if (!_entries.TryGetValue(documentUri, out Entry? entry))
			{
				entry = new Entry();
				_entries[documentUri] = entry;
			}

			entry.Count++;
		}
	}

	/// <summary>
	/// Ends the owed retry of a call, if it recorded one, and releases the calls that wait when it was the last one.
	/// </summary>
	internal void Settle(DocumentUri documentUri, RetryLease lease)
	{
		lock (_gate)
		{
			if (!lease.IsOwed || lease.IsSettled)
				return;

			lease.IsSettled = true;

			if (--_entries[documentUri].Count > 0)
				return;

			Entry entry = _entries[documentUri];

			_entries.Remove(documentUri);
			entry.Settled.TrySetResult();
		}
	}

	/// <summary>The retry that one update call owes, if any.</summary>
	internal sealed class RetryLease
	{
		internal bool IsOwed { get; set; }
		internal bool IsSettled { get; set; }
	}

	private sealed class Entry
	{
		internal TaskCompletionSource Settled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		internal int Count { get; set; }
	}
}
