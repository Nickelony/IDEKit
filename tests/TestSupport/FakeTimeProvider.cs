namespace Nickelony.Testing;

/// <summary>
/// Provides a manually advanced clock and timers so scheduling tests can run without wall-clock waits.
/// </summary>
/// <remarks>
/// Timers fire on the thread that calls <see cref="Advance"/>; do not advance from multiple threads.
/// A component may create timers on any thread while a test reads <see cref="ArmedTimerCount"/>.
/// </remarks>
internal sealed class FakeTimeProvider : TimeProvider
{
	private readonly object _timersSyncRoot = new();
	private readonly List<FakeTimer> _timers = [];

	private readonly long _timestampFrequency;
	private long _timestamp;

	/// <summary>
	/// Initializes a new instance of the <see cref="FakeTimeProvider"/> class with the default clock origin
	/// and frequency.
	/// </summary>
	public FakeTimeProvider()
		: this(TimeSpan.TicksPerHour, TimeSpan.TicksPerSecond) { }

	/// <param name="startTimestamp">The initial timestamp, expressed in provider ticks.</param>
	/// <param name="timestampFrequency">The number of ticks per second the provider reports.</param>
	public FakeTimeProvider(long startTimestamp, long timestampFrequency)
	{
		_timestamp = startTimestamp;
		_timestampFrequency = timestampFrequency;
	}

	/// <summary>
	/// The wall-clock time <see cref="GetUtcNow"/> reports; <see cref="Advance"/> moves it with the timestamp.
	/// </summary>
	public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UnixEpoch;

	/// <inheritdoc/>
	public override long TimestampFrequency => _timestampFrequency;

	public long ElapsedMilliseconds =>
		(GetTimestamp() / TimestampFrequency * 1000) + (GetTimestamp() % TimestampFrequency * 1000 / TimestampFrequency);

	/// <summary>
	/// The number of timers that are neither disposed nor idle, so a test shows that a component left no timer running.
	/// </summary>
	public int ArmedTimerCount
	{
		get
		{
			lock (_timersSyncRoot)
				return _timers.Count(timer => timer.IsArmed);
		}
	}

	/// <inheritdoc/>
	public override long GetTimestamp() => _timestamp;

	/// <inheritdoc/>
	public override DateTimeOffset GetUtcNow() => UtcNow;

	/// <summary>Advances the clock by the supplied delta and fires every timer that is due at the new time.</summary>
	/// <param name="delta">The amount of time to advance.</param>
	public void Advance(TimeSpan delta)
	{
		List<FakeTimer> dueTimers;

		_timestamp += delta.Ticks;
		UtcNow += delta;

		lock (_timersSyncRoot)
			dueTimers = [.. _timers.Where(timer => timer.DueTimestamp <= _timestamp)];

		// Callbacks run over a snapshot so a callback that schedules another timer cannot modify the list being enumerated.
		foreach (FakeTimer timer in dueTimers)
			timer.Fire();
	}

	/// <inheritdoc/>
	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		ArgumentNullException.ThrowIfNull(callback);

		var timer = new FakeTimer(this, callback, state);
		timer.Change(dueTime, period);

		lock (_timersSyncRoot)
			_timers.Add(timer);

		return timer;
	}

	/// <summary>A timer driven by <see cref="Advance"/> that repeats while its period is positive.</summary>
	private sealed class FakeTimer(FakeTimeProvider owner, TimerCallback callback, object? state) : ITimer
	{
		private bool _disposed;
		private long _periodTicks;

		/// <summary>
		/// The timestamp when the timer is due, or <see cref="long.MaxValue"/> while it is unscheduled.
		/// </summary>
		public long DueTimestamp { get; private set; } = long.MaxValue;

		/// <summary>Whether the timer is not disposed and has a due time.</summary>
		public bool IsArmed => !_disposed && DueTimestamp != long.MaxValue;

		/// <summary>Invokes the timer callback and reschedules the timer for a repeating period.</summary>
		public void Fire()
		{
			if (_disposed)
				return;

			DueTimestamp = _periodTicks > 0 ? DueTimestamp + _periodTicks : long.MaxValue;
			callback(state);
		}

		/// <inheritdoc/>
		public bool Change(TimeSpan dueTime, TimeSpan period)
		{
			if (_disposed)
				return false;

			DueTimestamp = dueTime == Timeout.InfiniteTimeSpan || dueTime < TimeSpan.Zero ? long.MaxValue : owner.GetTimestamp() + dueTime.Ticks;

			_periodTicks = period > TimeSpan.Zero ? period.Ticks : 0;
			return true;
		}

		/// <inheritdoc/>
		public void Dispose() => _disposed = true;

		/// <inheritdoc/>
		public ValueTask DisposeAsync()
		{
			Dispose();
			return ValueTask.CompletedTask;
		}
	}
}
