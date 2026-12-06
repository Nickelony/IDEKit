using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.Toolkit.AsyncCoordination.Requests;

/// <summary>
/// Keeps the newest request per key: a new request for a key cancels the previous one, and a close rejects
/// every later request.
/// </summary>
/// <typeparam name="TKey">
/// The key that identifies a request slot. The comparer given to the gate decides which keys share a slot.
/// </typeparam>
/// <remarks>
/// <para>
/// <see cref="Begin"/> admits a request and returns the lease that holds its slot until the request settles.
/// A superseded request is canceled outside the gate's lock, after the newer request is published, so a cancellation
/// callback never runs under the lock.
/// </para>
/// <para>
/// <see cref="Close"/> closes the gate and cancels every request. Closing never waits for a request in flight,
/// so it can be requested from inside one. A request that begins after the close receives a lease whose token
/// is already canceled and holds no slot.
/// </para>
/// </remarks>
public sealed class KeyedLatestRequestGate<TKey>
	where TKey : notnull
{
	// Admission, the closed flag and the slot map are read and written under this one lock: a request either supersedes the key's
	// previous source or is rejected once the gate closed, with no window in which a request can publish a source the close already passed.
	private readonly object _sync = new();
	private readonly Dictionary<TKey, CancellationTokenSource> _requests;
	private readonly Action<Exception> _reportFault;

	private bool _isClosed;

	/// <summary>Creates a gate with no request.</summary>
	/// <param name="comparer">
	/// Decides which keys share a request slot, or <see langword="null"/> for the default comparer of the key.
	/// </param>
	/// <param name="reportFault">
	/// Receives the exception of a cancellation callback that threw when the gate canceled a request, on the thread that
	/// canceled it, or <see langword="null"/> to drop it; an exception that the action throws propagates.
	/// </param>
	public KeyedLatestRequestGate(IEqualityComparer<TKey>? comparer = null, Action<Exception>? reportFault = null)
	{
		_requests = new Dictionary<TKey, CancellationTokenSource>(comparer);
		_reportFault = reportFault ?? DropFault;
	}

	/// <summary>Begins a request for a key, superseding any previous request for that key.</summary>
	/// <param name="key">The key whose slot the request takes.</param>
	/// <param name="cancellationToken">The caller token that the request's token links against.</param>
	/// <returns>
	/// The lease that holds the slot until it is disposed. Its token is canceled by a newer request
	/// for the key, by <see cref="Cancel"/>, by <see cref="Close"/> and by <paramref name="cancellationToken"/>,
	/// and it is already canceled when the gate closed.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public KeyedRequestLease<TKey> Begin(TKey key, CancellationToken cancellationToken)
	{
		if (key is null)
			throw new ArgumentNullException(nameof(key));

		CancellationToken freshToken;
		CancellationTokenSource? freshSource;

		CancellationTokenSource? previousSource;

		lock (_sync)
		{
			if (_isClosed)
				return new KeyedRequestLease<TKey>(gate: this, key, source: null, cancellationToken: new CancellationToken(canceled: true));

			freshSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

			// The token is captured while the source is still private to this call: once it is in the map a
			// concurrent cancel may dispose it, and reading Token from a disposed source throws.
			freshToken = freshSource.Token;

			_requests.TryGetValue(key, out previousSource);
			_requests[key] = freshSource;
		}

		// The superseded source is canceled after the lock is released, so a cancellation callback never runs under it.
		// The fresh source is already in the map, so the lease can always release the source it tracks.
		CancelAndDispose(previousSource);

		return new KeyedRequestLease<TKey>(gate: this, key, source: freshSource, cancellationToken: freshToken);
	}

	/// <summary>Cancels the request for a key, if any.</summary>
	/// <param name="key">The key whose request is canceled.</param>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public void Cancel(TKey key)
	{
		if (key is null)
			throw new ArgumentNullException(nameof(key));

		CancellationTokenSource? source;

		lock (_sync)
		{
			if (!_requests.Remove(key, out source))
				return;
		}

		CancelAndDispose(source);
	}

	/// <summary>Closes the gate and cancels every request.</summary>
	/// <remarks>
	/// The gate closes before the cancellation, so a request that begins after the lock is released is rejected
	/// instead of publishing a source that this call already passed. The method is idempotent.
	/// </remarks>
	public void Close()
	{
		CancellationTokenSource[] sources;

		lock (_sync)
		{
			_isClosed = true;

			if (_requests.Count == 0)
				return;

			sources = [.. _requests.Values];
			_requests.Clear();
		}

		foreach (CancellationTokenSource source in sources)
			CancelAndDispose(source);
	}

	/// <summary>Removes a settled request's own source from the map and disposes it.</summary>
	/// <param name="key">The key whose request settled.</param>
	/// <param name="source">The source that <see cref="Begin"/> published for the request.</param>
	internal void Settle(TKey key, CancellationTokenSource source)
	{
		lock (_sync)
		{
			// Remove only this request's own source: a newer request has already published a replacement, and
			// dropping that would strand it.
			if (_requests.TryGetValue(key, out CancellationTokenSource? current) && ReferenceEquals(current, source))
				_requests.Remove(key);
		}

		source.Dispose();
	}

	private void CancelAndDispose(CancellationTokenSource? source)
	{
		if (source is null)
			return;

		// A cancellation callback must not escape the gate's cleanup, and a source that its request already released has nothing left to cancel.
		CallbackContainment.TryCancel(source, _reportFault);

		source.Dispose();
	}

	private static void DropFault(Exception exception)
	{
		// The gate was given no receiver for the fault of a cancellation callback, which belongs to the request whose token it watches
		// and not to the call that canceled the request.
	}
}
