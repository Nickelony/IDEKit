namespace Nickelony.Lsp.Provider;

/// <summary>Holds the refresh of a changed document until its edits settle, so a burst of changes starts one refresh.</summary>
/// <remarks>
/// <para>
/// Only a change waits. A document that reaches the server as an open starts its refresh at once, and so does every document
/// while <see cref="LanguageServerFeatureProviderOptions.RefreshDebounceDelay"/> is zero. A changed document keeps its latest snapshot and one timer,
/// and the refresh starts with that snapshot once no later change has arrived for the delay.
/// </para>
/// <para>
/// A held refresh ends when its document is canceled or the debouncer is disposed, so a closed document or a disposed provider starts no refresh
/// and no timer outlives the provider.
/// </para>
/// </remarks>
internal sealed class DocumentRefreshDebouncer : IDisposable
{
	private readonly ProviderContext _context;
	private readonly Action<MirroredDocumentSnapshot> _startRefresh;
	private readonly TimeProvider _timeProvider;
	private readonly TimeSpan _delay;
	private readonly object _syncRoot = new();
	private readonly Dictionary<string, HeldRefresh> _held;

	private bool _isDisposed;

	/// <param name="context">The disposal, the tracked documents, the options and the logger the provider shares.</param>
	/// <param name="startRefresh">Starts the refresh of one document with the snapshot it is given.</param>
	/// <param name="timeProvider">The time provider of the debounce timers, or <see langword="null"/> for the system provider.</param>
	internal DocumentRefreshDebouncer(ProviderContext context, Action<MirroredDocumentSnapshot> startRefresh, TimeProvider? timeProvider = null)
	{
		_context = context;
		_startRefresh = startRefresh;
		_timeProvider = timeProvider ?? TimeProvider.System;
		_delay = context.Options.RefreshDebounceDelay;
		_held = new Dictionary<string, HeldRefresh>(context.Options.PathComparison.Comparer);
	}

	/// <summary>The number of documents whose refresh is held, for tests that observe a pending or a dropped refresh.</summary>
	internal int HeldCount
	{
		get
		{
			lock (_syncRoot)
				return _held.Count;
		}
	}

	/// <summary>Starts the refresh of a synchronized document now, or holds it until the document's changes settle.</summary>
	/// <param name="document">The synchronized tracked document snapshot.</param>
	/// <param name="kind">What the server received: a change waits for its edits to settle, and any other kind starts at once.</param>
	/// <remarks>
	/// A refresh that starts now makes the one held for the same document redundant unless the held snapshot is newer, so a restart replay
	/// or a rename that follows a burst starts one refresh, not two.
	/// </remarks>
	internal void Refresh(MirroredDocumentSnapshot document, DocumentSynchronizationKind kind)
	{
		if (kind == DocumentSynchronizationKind.Change && _delay > TimeSpan.Zero)
		{
			Hold(document);
			return;
		}

		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			if (_held.TryGetValue(document.FilePath, out HeldRefresh? held) && held.Document.Version <= document.Version)
				Release(held);
		}

		_startRefresh(document);
	}

	/// <summary>Drops the refresh held for one document path, if any.</summary>
	/// <param name="filePath">The normalized document path.</param>
	internal void Cancel(string filePath)
	{
		lock (_syncRoot)
		{
			if (_held.TryGetValue(filePath, out HeldRefresh? held))
				Release(held);
		}
	}

	/// <summary>Drops every held refresh and ignores later documents.</summary>
	public void Dispose()
	{
		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			_isDisposed = true;

			foreach (HeldRefresh held in _held.Values)
				held.Timer?.Dispose();

			_held.Clear();
		}
	}

	private void Hold(MirroredDocumentSnapshot document)
	{
		long now = _timeProvider.GetTimestamp();

		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			// The timer of a held refresh re-arms itself for the rest of the delay when it fires, so a change inside the delay
			// only moves the deadline, and no timer is created or changed per keystroke.
			if (_held.TryGetValue(document.FilePath, out HeldRefresh? held))
			{
				held.Document = document;
				held.LastChangeTimestamp = now;

				return;
			}

			var created = new HeldRefresh(document, now);
			created.Timer = _timeProvider.CreateTimer(callback: HandleTimer, state: created, dueTime: _delay, period: Timeout.InfiniteTimeSpan);
			_held.Add(created.Key, created);
		}
	}

	private void HandleTimer(object? state)
	{
		if (state is not HeldRefresh due)
			return;

		MirroredDocumentSnapshot document;

		lock (_syncRoot)
		{
			// A canceled or released entry, or one a newer entry replaced, belongs to a timer that was already running when it was dropped.
			if (_isDisposed || !_held.TryGetValue(due.Key, out HeldRefresh? held) || !ReferenceEquals(held, due))
				return;

			TimeSpan remaining = _delay - _timeProvider.GetElapsedTime(due.LastChangeTimestamp);

			if (remaining > TimeSpan.Zero)
			{
				due.Timer?.Change(remaining, Timeout.InfiniteTimeSpan);
				return;
			}

			Release(due);
			document = due.Document;
		}

		if (_context.Disposal.IsDisposed || !_context.Documents.IsTrackedNormalized(document.FilePath))
			return;

		try
		{
			_startRefresh(document);
		}
		catch (Exception exception)
		{
			// The timer callback is the top of its thread, so a fault must not escape it.
			_context.LogBestEffortFailure("held refresh", document.FilePath, exception);
		}
	}

	// The caller holds _syncRoot.
	private void Release(HeldRefresh held)
	{
		_held.Remove(held.Key);
		held.Timer?.Dispose();
	}

	private sealed class HeldRefresh(MirroredDocumentSnapshot document, long lastChangeTimestamp)
	{
		internal string Key { get; } = document.FilePath;

		internal MirroredDocumentSnapshot Document { get; set; } = document;

		internal long LastChangeTimestamp { get; set; } = lastChangeTimestamp;

		internal ITimer? Timer { get; set; }
	}
}
