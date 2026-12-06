namespace Nickelony.Toolkit.QuickPick;

/// <summary>
/// Keeps the recently accepted keys of each mode: the latest first, each key once, at most a fixed number per mode.
/// </summary>
/// <remarks>
/// The tracker owns the move-to-front and capacity rules, and a host store only reads and writes the document.
/// It starts loading the store when created and saves the whole document after each record, one save at a time.
/// A store that throws is contained: a failed save keeps the keys in memory for the session, and a failed load starts
/// with no keys and saves nothing, because the whole-document save would replace a document the tracker never read.
/// A save that returns <see langword="false"/> is reported to the fault callback like one that throws.
/// Disposal cancels the load only; a requested save runs to its end, so the key of the last accept is kept
/// when its command closes the quick pick. Its members run on the controller's dispatcher thread, where the store's
/// awaits resume.
/// </remarks>
internal sealed class QuickPickRecentTracker : IDisposable
{
	private readonly Dictionary<string, List<string>> _keysByPrefix = new(StringComparer.Ordinal);
	private readonly IQuickPickRecentStore? _store;
	private readonly int _maxItems;
	private readonly Action<Exception> _reportFault;
	private readonly CancellationTokenSource _loadCancellation = new();
	private readonly CancellationToken _loadToken;

	private bool _isSaving;
	private bool _isSavePending;
	private bool _isDocumentUnread;

	/// <param name="store">
	/// The store that persists the keys, or <see langword="null"/> to keep them for the life of the tracker.
	/// </param>
	/// <param name="maxItems">The largest number of keys kept per mode.</param>
	/// <param name="reportFault">Reports a fault of the store.</param>
	internal QuickPickRecentTracker(IQuickPickRecentStore? store, int maxItems, Action<Exception> reportFault)
	{
		_store = store;
		_maxItems = maxItems;
		_reportFault = reportFault;
		_loadToken = _loadCancellation.Token;

		WhenLoadedAsync = store is null ? Task.CompletedTask : LoadAsync(store);
	}

	/// <summary>Whether the store has answered, or there is no store.</summary>
	internal bool IsLoaded => WhenLoadedAsync.IsCompleted;

	/// <summary>A task that completes once the store has answered and never faults.</summary>
	internal Task WhenLoadedAsync { get; }

	/// <summary>A task that completes once every save that was requested so far has ended and never faults.</summary>
	internal Task WhenSavedAsync { get; private set; } = Task.CompletedTask;

	/// <summary>Returns the keys of a mode.</summary>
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

		if (keys.Count > _maxItems)
			keys.RemoveRange(_maxItems, keys.Count - _maxItems);

		if (_store is null)
			return;

		_isSavePending = true;

		if (_isSaving)
			return;

		_isSaving = true;
		WhenSavedAsync = SaveAsync(_store);
	}

	/// <summary>Cancels the load that is in flight and leaves a save to finish; a repeated call does nothing.</summary>
	public void Dispose()
	{
		if (_loadCancellation.IsCancellationRequested)
			return;

		_loadCancellation.Cancel();
		_loadCancellation.Dispose();
	}

	private async Task LoadAsync(IQuickPickRecentStore store)
	{
		try
		{
			IReadOnlyDictionary<string, IReadOnlyList<string>>? loaded = await store.LoadAsync(_loadToken).ConfigureAwait(true);

			if (loaded is not null)
				Adopt(loaded);
		}
		catch (OperationCanceledException) when (_loadToken.IsCancellationRequested)
		{
			// The controller was disposed while the store loaded, so the document stays unread and nothing saves over it.
			_isDocumentUnread = true;
		}
		catch (Exception exception)
		{
			// A save of this run's keys alone would replace the document that could not be read, so none runs.
			_isDocumentUnread = true;
			_reportFault(exception);
		}
	}

	// The save waits for the load, so the first save never replaces the stored document with only the keys of this run, and it stays away from
	// a document that could not be read. Records that arrive while a save runs share the next save.
	private async Task SaveAsync(IQuickPickRecentStore store)
	{
		try
		{
			await WhenLoadedAsync.ConfigureAwait(true);

			while (_isSavePending && !_isDocumentUnread)
			{
				_isSavePending = false;

				var snapshot = _keysByPrefix.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)[.. pair.Value], StringComparer.Ordinal);

				bool kept;

				try
				{
					// A requested save runs to its end, so the token that cancels the load does not reach it.
					kept = await store.SaveAsync(snapshot, CancellationToken.None).ConfigureAwait(true);
				}
				catch (Exception exception)
				{
					_reportFault(exception);
					continue;
				}

				if (!kept)
					_reportFault(new IOException("The recent-items store did not keep the keys, so the next accept saves the whole document again."));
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
			List<string> adopted = [.. recorded.Concat(keys.Where(key => key is not null)).Distinct(StringComparer.Ordinal).Take(_maxItems)];

			if (adopted.Count > 0)
				_keysByPrefix[prefix] = adopted;
		}
	}
}
