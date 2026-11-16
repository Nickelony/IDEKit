namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>
/// Remembers the changes that the tree made itself for a short while, so the watcher's report of the same change
/// reloads nothing.
/// </summary>
/// <remarks>
/// The model is already current after the tree's own operation, so the ledger is an optimization
/// against a reload and a flicker and not a correctness need: an event that nobody expected reloads its folder,
/// and a reload is idempotent. An expectation names a path and the kind of change, ends after its window,
/// and answers one event, so a later change of the same path by someone else is not hidden.
/// </remarks>
internal sealed class FileChangeEchoLedger
{
	private readonly object _syncRoot = new();

	private readonly Dictionary<string, long> _createdUntil;
	private readonly Dictionary<string, long> _deletedUntil;

	private readonly TimeProvider _timeProvider;
	private readonly TimeSpan _window;

	internal FileChangeEchoLedger(TimeProvider timeProvider, TimeSpan window, IEqualityComparer<string> comparer)
	{
		_timeProvider = timeProvider;
		_window = window;
		_createdUntil = new Dictionary<string, long>(comparer);
		_deletedUntil = new Dictionary<string, long>(comparer);
	}

	internal void Expect(IEnumerable<string> created, IEnumerable<string> deleted)
	{
		long now = _timeProvider.GetTimestamp();
		long until = now + (long)(_window.TotalSeconds * _timeProvider.TimestampFrequency);

		lock (_syncRoot)
		{
			// An expectation that nothing used ends with its window, so the ledger does not grow with the operations of a long session.
			RemoveExpired(_createdUntil, now);
			RemoveExpired(_deletedUntil, now);

			foreach (string path in created)
				_createdUntil[path] = until;

			foreach (string path in deleted)
				_deletedUntil[path] = until;
		}
	}

	/// <summary>Tells whether a reported change is the echo of an expected one, and uses the expectation up.</summary>
	/// <param name="path">The path the watcher reported.</param>
	/// <param name="kind">How the path changed; only a creation and a deletion can be expected.</param>
	internal bool TryConsume(string path, FileChangeKind kind)
	{
		Dictionary<string, long>? expected = kind switch
		{
			FileChangeKind.Created => _createdUntil,
			FileChangeKind.Deleted => _deletedUntil,
			_ => null,
		};

		if (expected is null)
			return false;

		long now = _timeProvider.GetTimestamp();

		lock (_syncRoot)
		{
			if (!expected.Remove(path, out long until))
				return false;

			return until >= now;
		}
	}

	private static void RemoveExpired(Dictionary<string, long> expected, long now)
	{
		foreach (string path in expected.Where(pair => pair.Value < now).Select(pair => pair.Key).ToList())
			_ = expected.Remove(path);
	}
}
