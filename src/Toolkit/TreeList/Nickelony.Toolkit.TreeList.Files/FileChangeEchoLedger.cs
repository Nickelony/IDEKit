namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>Remembers the paths that the tree changed itself for a short while, so the watcher's report of the same change reloads nothing.</summary>
/// <remarks>
/// The model is already current after the tree's own operation, so the ledger is an optimization against a reload and a flicker
/// and not a correctness need: an event for a path that nobody expected reloads its folder, and a reload is idempotent. An expectation ends
/// after its window.
/// </remarks>
internal sealed class FileChangeEchoLedger
{
	private readonly object _syncRoot = new();
	private readonly Dictionary<string, long> _expectedUntil;
	private readonly TimeProvider _timeProvider;
	private readonly TimeSpan _window;

	internal FileChangeEchoLedger(TimeProvider timeProvider, TimeSpan window, IEqualityComparer<string> comparer)
	{
		_timeProvider = timeProvider;
		_window = window;
		_expectedUntil = new Dictionary<string, long>(comparer);
	}

	internal void Expect(IEnumerable<string> paths)
	{
		long until = _timeProvider.GetTimestamp() + (long)(_window.TotalSeconds * _timeProvider.TimestampFrequency);

		lock (_syncRoot)
		{
			foreach (string path in paths)
				_expectedUntil[path] = until;
		}
	}

	/// <summary>Tells whether a reported path is the echo of an expected change.</summary>
	internal bool IsExpected(string path)
	{
		long now = _timeProvider.GetTimestamp();

		lock (_syncRoot)
		{
			if (!_expectedUntil.TryGetValue(path, out long until))
				return false;

			if (until >= now)
				return true;

			_ = _expectedUntil.Remove(path);
			return false;
		}
	}
}
