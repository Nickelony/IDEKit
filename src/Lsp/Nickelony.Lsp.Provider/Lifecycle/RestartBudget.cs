namespace Nickelony.Lsp.Provider;

/// <summary>Counts the successful starts of the server in a sliding time window, and says when the provider has restarted it too often.</summary>
/// <remarks>
/// The first start is no restart, so a budget of <c>n</c> restarts allows <c>n + 1</c> starts in the window. Once a start is refused,
/// the budget stays exhausted, which makes the failed state last until the provider is recreated. The caller records only the starts that follow
/// a session which exited or lost its connection.
/// </remarks>
internal sealed class RestartBudget
{
	private readonly object _syncRoot = new();
	private readonly Queue<long> _startTimestamps = new();

	private readonly int _maxRestarts;
	private readonly TimeSpan _window;
	private readonly TimeProvider _timeProvider;

	private bool _isExhausted;

	/// <param name="maxRestarts">The restarts allowed in the window.</param>
	/// <param name="window">The sliding time span the starts are counted in.</param>
	/// <param name="timeProvider">The clock that stamps the starts.</param>
	internal RestartBudget(int maxRestarts, TimeSpan window, TimeProvider timeProvider)
	{
		_maxRestarts = maxRestarts;
		_window = window;
		_timeProvider = timeProvider;
	}

	/// <summary>Whether a start was refused, after which the budget stays exhausted.</summary>
	internal bool IsExhausted
	{
		get
		{
			lock (_syncRoot)
				return _isExhausted;
		}
	}

	/// <summary>Records one successful start at the current time.</summary>
	internal void RecordStart()
	{
		lock (_syncRoot)
			_startTimestamps.Enqueue(_timeProvider.GetTimestamp());
	}

	/// <summary>Checks whether one more start fits the window, and exhausts the budget when it does not.</summary>
	/// <param name="startsInWindow">The number of successful starts inside the window, which the refusal reports.</param>
	/// <returns><see langword="true"/> when the start may run; otherwise, <see langword="false"/>.</returns>
	internal bool TryAdmitStart(out int startsInWindow)
	{
		lock (_syncRoot)
		{
			while (_startTimestamps.Count > 0 && _timeProvider.GetElapsedTime(_startTimestamps.Peek()) > _window)
				_startTimestamps.Dequeue();

			startsInWindow = _startTimestamps.Count;

			// The first start of the window is no restart, so one more start than the limit has already run when the limit is spent.
			if (_isExhausted || startsInWindow > _maxRestarts)
			{
				_isExhausted = true;
				return false;
			}

			return true;
		}
	}
}
