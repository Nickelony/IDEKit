using System.Diagnostics;

namespace Nickelony.Toolkit.Commands.Mcp.Lua;

/// <summary>
/// Cancels a script when its time is used up, and stops counting while the script waits for the person.
/// </summary>
/// <remarks>
/// A script that calls a command the person has not approved waits for the answer, which can take longer than the time
/// of the whole script. That wait is the person's time and not the script's, so the script pauses the timer
/// around it and the timer resumes with the time it had left.
/// </remarks>
internal sealed class LuaScriptTimer : IDisposable
{
	private readonly object _sync = new();
	private readonly CancellationTokenSource _run;
	private readonly Timer _timer;

	private TimeSpan _remaining;
	private long _resumedAt;
	private int _pauses;

	/// <param name="allowed">The time the script may run.</param>
	/// <param name="run">The source that ends the script, which the timer cancels when the time is used up.</param>
	internal LuaScriptTimer(TimeSpan allowed, CancellationTokenSource run)
	{
		_run = run;
		_remaining = allowed;
		_resumedAt = Stopwatch.GetTimestamp();
		_timer = new Timer(callback: _ => Expire(), state: null, dueTime: allowed, period: Timeout.InfiniteTimeSpan);
	}

	/// <summary>
	/// Stops counting until the matching <see cref="Resume"/>; pauses nest, and the timer counts again when the last
	/// one ends.
	/// </summary>
	internal void Pause()
	{
		lock (_sync)
		{
			if (_pauses++ > 0)
				return;

			_remaining = TimeSpan.FromTicks(Math.Max(0, (_remaining - Stopwatch.GetElapsedTime(_resumedAt)).Ticks));
			_timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		}
	}

	/// <summary>Counts again with the time that was left when the pause began.</summary>
	internal void Resume()
	{
		lock (_sync)
		{
			if (--_pauses > 0)
				return;

			_resumedAt = Stopwatch.GetTimestamp();
			_timer.Change(_remaining, Timeout.InfiniteTimeSpan);
		}
	}

	public void Dispose() => _timer.Dispose();

	private void Expire()
	{
		try
		{
			_run.Cancel();
		}
		catch (ObjectDisposedException)
		{
			// The script ended first, and nothing is left to cancel.
		}
	}
}
