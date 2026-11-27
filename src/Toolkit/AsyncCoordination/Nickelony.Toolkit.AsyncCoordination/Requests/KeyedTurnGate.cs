namespace Nickelony.Toolkit.AsyncCoordination.Requests;

/// <summary>Lets one caller at a time work on a key, in the order the callers arrived, and lets work on different keys run side by side.</summary>
/// <typeparam name="TKey">The type of the key, such as the path of a file.</typeparam>
/// <remarks>
/// <para>
/// A read-modify-write of one file takes a turn on the path of the file, so two writers in one process never interleave their
/// reads and writes, while a write to another file does not wait. A caller that is canceled while it waits for its turn
/// leaves the line and never holds one.
/// </para>
/// <para>
/// The gate keeps an entry for a key only while a caller holds or awaits a turn on it, so a long-lived gate does not grow with
/// the number of keys it has seen. It coordinates the callers of one gate instance and nothing outside the process; a gate that
/// guards a resource that several processes use needs <see cref="Threading.CrossProcessGate"/> or a lock file as well.
/// </para>
/// </remarks>
public sealed class KeyedTurnGate<TKey>
	where TKey : notnull
{
	private readonly object _sync = new();
	private readonly Dictionary<TKey, Entry> _entries;

	/// <summary>Creates a gate that compares keys with the default comparer of the key type.</summary>
	public KeyedTurnGate()
		: this(null) { }

	/// <summary>Creates a gate that compares keys with a comparer, such as an ignore-case comparer for paths on Windows.</summary>
	/// <param name="comparer">The comparer, or <see langword="null"/> for the default comparer of the key type.</param>
	public KeyedTurnGate(IEqualityComparer<TKey>? comparer) => _entries = new Dictionary<TKey, Entry>(comparer);

	/// <summary>The number of keys on which a caller holds or awaits a turn now.</summary>
	public int ActiveKeyCount
	{
		get
		{
			lock (_sync)
				return _entries.Count;
		}
	}

	/// <summary>Waits for the turn on a key.</summary>
	/// <param name="key">The key to work on.</param>
	/// <param name="cancellationToken">A token that can cancel the wait for the turn.</param>
	/// <returns>The turn, which the caller disposes when it is done; disposing it again does nothing.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled before the turn came.</exception>
	/// <remarks>
	/// The continuation resumes on the thread pool, so a caller that touches a UI element after the wait marshals itself.
	/// A turn is not reentrant: a caller that asks for a key it holds waits for itself.
	/// </remarks>
	public async Task<IDisposable> EnterAsync(TKey key, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);

		Entry entry;

		lock (_sync)
		{
			if (_entries.TryGetValue(key, out Entry? existing))
			{
				entry = existing;
			}
			else
			{
				entry = new Entry();
				_entries.Add(key, entry);
			}

			entry.Callers++;
		}

		try
		{
			await entry.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			Leave(key, entry);

			throw;
		}

		return new TurnHandle(this, key, entry);
	}

	private void Leave(TKey key, Entry entry)
	{
		lock (_sync)
		{
			if (--entry.Callers == 0)
				_ = _entries.Remove(key);
		}
	}

	private sealed class Entry
	{
		internal SemaphoreSlim Semaphore { get; } = new(1, 1);

		internal int Callers { get; set; }
	}

	private sealed class TurnHandle(KeyedTurnGate<TKey> gate, TKey key, Entry entry) : IDisposable
	{
		private int _isReleased;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _isReleased, 1) != 0)
				return;

			_ = entry.Semaphore.Release();
			gate.Leave(key, entry);
		}
	}
}
