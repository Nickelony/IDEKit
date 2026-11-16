namespace Nickelony.Lsp.Provider;

/// <summary>
/// Counts the consecutive request timeouts of the newest connection generation and decides when a timeout-driven
/// restart is due.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A settlement from a superseded connection generation is ignored: only a generation at least as new as the tracked
/// one may clear the streak and the once-per-generation restart latch. A late success from a replaced connection
/// cannot mask consecutive timeouts on the active one.
/// </description>
/// </item>
/// <item>
/// <description>
/// A timeout on a newer generation than the tracked one starts a streak for that generation, and a timeout on an older
/// one is ignored. A restart is due once per generation, when the streak reaches the threshold; a zero threshold
/// disables the restart.
/// </description>
/// </item>
/// <item>
/// <description>
/// Timeouts of requests that waited together count as one. A timeout whose request started before the last
/// counted timeout is not counted, so the requests that one document change sends at once, such as a diagnostics pull
/// and a semantic tokens request, add one to the streak when a slow server answers neither.
/// </description>
/// </item>
/// <item>
/// <description>
/// A server that answers nothing still reaches the threshold, because each later request starts after the last
/// counted timeout.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class RequestTimeoutCounter
{
	private readonly object _syncRoot = new();

	private int _consecutiveTimeouts;

	// The connection generation the bookkeeping currently applies to; reset when a request settles on its generation or a new generation
	// finishes starting.
	private long _trackingGeneration = -1;

	private long _restartRequestedGeneration = -1;

	// The clock timestamp at which the last counted timeout fired; a request that started before it waited during that timeout.
	private long _lastCountedTimeoutTimestamp = long.MinValue;

	// Set when the provider ended a session on its own account, and cleared by the start that replaces that session.
	private bool _hasPendingRestartRequest;

	/// <param name="restartThreshold">
	/// The number of consecutive timeouts on one generation that makes a restart due, or <c>0</c> to disable
	/// timeout-driven restarts.
	/// </param>
	internal RequestTimeoutCounter(int restartThreshold) => RestartThreshold = restartThreshold;

	/// <summary>
	/// The number of consecutive timeouts on one generation that makes a restart due, or <c>0</c> when restarts
	/// are disabled.
	/// </summary>
	internal int RestartThreshold { get; }

	/// <summary>
	/// The connection generation the bookkeeping applies to, or <c>-1</c> before the first settlement or timeout.
	/// </summary>
	/// <remarks>
	/// A test reads this state; production code never branches on it.
	/// </remarks>
	internal long TrackedGeneration
	{
		get
		{
			lock (_syncRoot)
				return _trackingGeneration;
		}
	}

	/// <summary>The consecutive timeouts counted for the tracked generation.</summary>
	/// <remarks>
	/// A test reads this state; production code never branches on it.
	/// </remarks>
	internal int ConsecutiveTimeouts
	{
		get
		{
			lock (_syncRoot)
				return _consecutiveTimeouts;
		}
	}

	/// <summary>
	/// Resets the bookkeeping after a request settled on its connection generation without timing out, or after a new
	/// connection generation finished starting successfully.
	/// </summary>
	/// <param name="connectionGeneration">
	/// The connection generation that settled without timing out or finished starting.
	/// </param>
	internal void Reset(long connectionGeneration)
	{
		lock (_syncRoot)
		{
			if (connectionGeneration < _trackingGeneration)
				return;

			_trackingGeneration = connectionGeneration;
			_consecutiveTimeouts = 0;
			_restartRequestedGeneration = -1;
			_lastCountedTimeoutTimestamp = long.MinValue;
		}
	}

	/// <summary>
	/// Records that the provider is ending the session of a connection generation because its requests kept timing out.
	/// </summary>
	/// <remarks>
	/// The caller records the request before it ends the session, so a start that settles as soon as the session
	/// ends finds it, and withdraws it with <see cref="WithdrawRestartRequest"/> when the session was not ended.
	/// </remarks>
	internal void RecordRestartRequested()
	{
		lock (_syncRoot)
			_hasPendingRestartRequest = true;
	}

	/// <summary>
	/// Withdraws the request that <see cref="RecordRestartRequested"/> recorded for a session that was not ended
	/// after all.
	/// </summary>
	internal void WithdrawRestartRequest()
	{
		lock (_syncRoot)
			_hasPendingRestartRequest = false;
	}

	/// <summary>Whether the provider ended the session that the start in progress replaces.</summary>
	internal bool IsRestartRequested
	{
		get
		{
			lock (_syncRoot)
				return _hasPendingRestartRequest;
		}
	}

	/// <summary>Takes the record that the provider ended the session that the start in progress replaces.</summary>
	/// <returns>
	/// <see langword="true"/> when the provider ended that session itself, so the start is no sign of a server
	/// that dies on its own; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool TryTakeRestartRequest()
	{
		lock (_syncRoot)
		{
			bool wasRequested = _hasPendingRestartRequest;
			_hasPendingRestartRequest = false;

			return wasRequested;
		}
	}

	/// <summary>Records one request timeout for its connection generation.</summary>
	/// <param name="connectionGeneration">The connection generation the timed-out attempt observed.</param>
	/// <param name="startedTimestamp">
	/// The clock timestamp at which the timed-out attempt started, from the clock that drives the timeouts.
	/// </param>
	/// <param name="timedOutTimestamp">The clock timestamp at which the attempt's timeout was due.</param>
	/// <returns>
	/// The consecutive timeouts on that generation, whether this timeout was counted, and whether a restart
	/// is due now, which is at most once per generation.
	/// </returns>
	/// <remarks>
	/// A timeout is not counted when its attempt started before the last counted timeout, because that attempt waited
	/// during the timeout already counted, or when its generation is older than the tracked one, because a replaced
	/// connection cannot add to the streak of the active one.
	/// </remarks>
	internal (int ConsecutiveTimeouts, bool Counted, bool RestartDue) RecordTimeout(
		long connectionGeneration,
		long startedTimestamp,
		long timedOutTimestamp
	)
	{
		lock (_syncRoot)
		{
			if (connectionGeneration < _trackingGeneration)
				return (_consecutiveTimeouts, false, false);

			if (_trackingGeneration != connectionGeneration)
			{
				_trackingGeneration = connectionGeneration;
				_consecutiveTimeouts = 0;
				_restartRequestedGeneration = -1;
				_lastCountedTimeoutTimestamp = long.MinValue;
			}

			if (startedTimestamp < _lastCountedTimeoutTimestamp)
				return (_consecutiveTimeouts, false, false);

			_lastCountedTimeoutTimestamp = timedOutTimestamp;

			int count = ++_consecutiveTimeouts;
			bool restartDue = false;

			if (RestartThreshold > 0 && count >= RestartThreshold && _restartRequestedGeneration != connectionGeneration)
			{
				_restartRequestedGeneration = connectionGeneration;
				restartDue = true;
			}

			return (count, true, restartDue);
		}
	}
}
