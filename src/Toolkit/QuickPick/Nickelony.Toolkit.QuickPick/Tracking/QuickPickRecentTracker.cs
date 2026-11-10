namespace Nickelony.Toolkit.QuickPick;

/// <summary>Keeps the recently accepted keys of each mode: the latest first, each key once, at most a fixed number per mode.</summary>
/// <remarks>
/// The tracker owns the move-to-front and the capacity rules once, and a host store only reads and writes the document. It starts loading
/// the store when it is created and saves the whole document after each record, one save at a time. A store that throws is contained: a failed load
/// starts with no keys, and a failed save keeps the keys in memory for the session. Every member runs on the dispatcher thread of the controller,
/// and the store's awaits resume there.
/// </remarks>
internal sealed class QuickPickRecentTracker : IDisposable
{
	private readonly Dictionary<string, List<string>> _keysByPrefix = new(StringComparer.Ordinal);
	private readonly IQuickPickRecentStore? _store;
	private readonly int _capacity;
	private readonly Action<Exception> _reportFault;
	private readonly CancellationTokenSource _cancellation = new();
	private readonly CancellationToken _token;
	private readonly Task _loadTask;

	private Task _saveTask = Task.CompletedTask;

	private bool _isSaving;
	private bool _isSavePending;

	/// <param name="store">The store that persists the keys, or <see langword="null"/> to keep them for the life of the tracker.</param>
	/// <param name="capacity">The number of keys kept per mode.</param>
	/// <param name="reportFault">Reports a fault of the store.</param>
	internal QuickPickRecentTracker(IQuickPickRecentStore? store, int capacity, Action<Exception> reportFault)
	{
		_store = store;
		_capacity = capacity;
		_reportFault = reportFault;
		_token = _cancellation.Token;
		_loadTask = store is null ? Task.CompletedTask : LoadAsync(store);
	}

	/// <summary>Gets a value that indicates whether the store has answered, or there is no store.</summary>
	internal bool IsLoaded => _loadTask.IsCompleted;

	/// <summary>Gets a task that completes once the store has answered and never faults.</summary>
	internal Task WhenLoadedAsync => _loadTask;

	/// <summary>Gets a task that completes once every save that was requested so far has ended and never faults.</summary>
	internal Task WhenSavedAsync => _saveTask;

	/// <summary>Gets the keys of a mode.</summary>
	/// <param name="prefix">The prefix the mode was offered under.</param>
	/// <returns>A copy of the keys, the latest first.</returns>
	internal IReadOnlyList<string> GetRecentKeys(string prefix) => _keysByPrefix.TryGetValue(prefix, out List<string>? keys) ? [.. keys] : [];

	/// <summary>Records an accepted key as the latest of its mode and requests a save of the document.</summary>
	/// <param name="prefix">The prefix the mode was offered under.</param>
	/// <param name="key">The key of the accepted item.</param>
	internal void Record(string prefix, string key)
	{
		if (!_keysByPrefix.TryGetValue(prefix, out List<string>? keys))
			_keysByPrefix[prefix] = keys = [];

		keys.Remove(key);
		keys.Insert(0, key);

		if (keys.Count > _capacity)
			keys.RemoveRange(_capacity, keys.Count - _capacity);

		if (_store is null)
			return;

		_isSavePending = true;

		if (_isSaving)
			return;

		_isSaving = true;
		_saveTask = SaveAsync(_store);
	}

	/// <summary>Cancels the load and the save that are in flight; a repeated call does nothing.</summary>
	public void Dispose()
	{
		if (_cancellation.IsCancellationRequested)
			return;

		_cancellation.Cancel();
		_cancellation.Dispose();
	}

	private async Task LoadAsync(IQuickPickRecentStore store)
	{
		try
		{
			IReadOnlyDictionary<string, IReadOnlyList<string>>? loaded = await store.LoadAsync(_token).ConfigureAwait(true);

			if (loaded is not null)
				Adopt(loaded);
		}
		catch (OperationCanceledException) when (_token.IsCancellationRequested)
		{
			// The controller was disposed while the store loaded.
		}
		catch (Exception exception)
		{
			_reportFault(exception);
		}
	}

	// The save waits for the load, so the first save never replaces the stored document with only the keys of this run. Records that arrive
	// while a save runs share the next save.
	private async Task SaveAsync(IQuickPickRecentStore store)
	{
		try
		{
			await _loadTask.ConfigureAwait(true);

			while (_isSavePending && !_token.IsCancellationRequested)
			{
				_isSavePending = false;

				var snapshot = _keysByPrefix.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)[.. pair.Value], StringComparer.Ordinal);

				try
				{
					await store.SaveAsync(snapshot, _token).ConfigureAwait(true);
				}
				catch (OperationCanceledException) when (_token.IsCancellationRequested)
				{
					return;
				}
				catch (Exception exception)
				{
					_reportFault(exception);
				}
			}
		}
		finally
		{
			_isSaving = false;
		}
	}

	// Keys recorded before the load ended stay first; the stored keys follow them.
	private void Adopt(IReadOnlyDictionary<string, IReadOnlyList<string>> loaded)
	{
		foreach ((string prefix, IReadOnlyList<string> keys) in loaded)
		{
			if (prefix is null || keys is null)
				continue;

			// A hand-edited document can repeat a key or hold more than the capacity, so the tracker restores its own rules.
			IEnumerable<string> recorded = _keysByPrefix.TryGetValue(prefix, out List<string>? current) ? current : [];
			List<string> adopted = [.. recorded.Concat(keys.Where(key => key is not null)).Distinct(StringComparer.Ordinal).Take(_capacity)];

			if (adopted.Count > 0)
				_keysByPrefix[prefix] = adopted;
		}
	}
}
