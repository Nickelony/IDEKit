namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// Calls back once, one interval after it is armed, so a supervisor whose root is missing starts its watcher again.
/// </summary>
/// <remarks>
/// The timer fires once per arming and never repeats on its own: the start that the callback runs arms
/// it again when the root is still missing. Arming after disposal does nothing.
/// </remarks>
internal sealed class RootRetryTimer : IDisposable
{
	private readonly object _syncRoot = new();
	private readonly TimeSpan _interval;
	private readonly ITimer _timer;

	private bool _isDisposed;

	/// <param name="interval">The time between an arming and the callback.</param>
	/// <param name="timeProvider">The clock that creates the timer.</param>
	/// <param name="onElapsed">
	/// Invoked on a thread of the clock; it returns promptly and leaves the start to a background task.
	/// </param>
	internal RootRetryTimer(TimeSpan interval, TimeProvider timeProvider, Action onElapsed)
	{
		_interval = interval;

		_timer = timeProvider.CreateTimer(
			callback: _ => onElapsed(),
			state: null,
			dueTime: Timeout.InfiniteTimeSpan,
			period: Timeout.InfiniteTimeSpan
		);
	}

	/// <summary>Schedules the callback one interval from now, replacing an arming that has not fired yet.</summary>
	internal void Arm()
	{
		lock (_syncRoot)
		{
			if (!_isDisposed)
				_timer.Change(_interval, Timeout.InfiniteTimeSpan);
		}
	}

	public void Dispose()
	{
		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			_isDisposed = true;
		}

		_timer.Dispose();
	}
}
