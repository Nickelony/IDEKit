namespace Nickelony.Lsp.Provider;

/// <summary>
/// Counts the restarts of the server in a sliding time window, and says when the provider has restarted it too often.
/// </summary>
/// <remarks>
/// A restart is a start that follows a session which exited or lost its connection, or one that the provider
/// ended because its requests kept timing out; the first start and a resumed replay are no restarts. The provider keeps
/// one budget for the restarts of a server that died and another for the restarts that timeouts caused, so each kind
/// ends in the failed state on its own. Once a restart is refused, the budget stays exhausted, which makes the failed
/// state last until <see cref="Reset"/> clears it or the provider is recreated.
/// </remarks>
internal sealed class RestartBudget
{
	private readonly object _syncRoot = new();
	private readonly Queue<long> _restartTimestamps = new();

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

	/// <summary>Whether a restart was refused, after which the budget stays exhausted.</summary>
	internal bool IsExhausted
	{
		get
		{
			lock (_syncRoot)
				return _isExhausted;
		}
	}

	/// <summary>
	/// Forgets the recorded restarts and clears the exhausted state, so the next restart is admitted.
	/// </summary>
	internal void Reset()
	{
		lock (_syncRoot)
		{
			_restartTimestamps.Clear();
			_isExhausted = false;
		}
	}

	/// <summary>Records one successful restart at the current time.</summary>
	internal void RecordRestart()
	{
		lock (_syncRoot)
			_restartTimestamps.Enqueue(_timeProvider.GetTimestamp());
	}

	/// <summary>Checks whether one more restart fits the window, and exhausts the budget when it does not.</summary>
	/// <param name="restartsInWindow">The number of restarts inside the window, which the refusal reports.</param>
	/// <returns><see langword="true"/> when the restart may run; otherwise, <see langword="false"/>.</returns>
	internal bool TryAdmitRestart(out int restartsInWindow)
	{
		lock (_syncRoot)
		{
			while (_restartTimestamps.Count > 0 && _timeProvider.GetElapsedTime(_restartTimestamps.Peek()) > _window)
				_restartTimestamps.Dequeue();

			restartsInWindow = _restartTimestamps.Count;

			if (_isExhausted || restartsInWindow >= _maxRestarts)
			{
				_isExhausted = true;
				return false;
			}

			return true;
		}
	}
}
