using System.Text.RegularExpressions;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Reads the lines of one run of a task through its matchers, and publishes the problems of each cycle.
/// </summary>
/// <remarks>
/// A cycle is the whole run of a task that is not a background task, and the span between a begin line and an end line
/// of a background task. The stream of standard output and the stream of standard error call <see cref="HandleLine"/>
/// from two threads, so one lock keeps the lines, the sessions, and the callbacks in one order.
/// </remarks>
internal sealed class TaskOutputSession
{
	private readonly object _gate = new();
	private readonly string _taskName;
	private readonly bool _isBackground;
	private readonly IReadOnlyList<(ProblemMatcher Matcher, string? BaseDirectory)> _matchers;
	private readonly Action<string>? _outputLineReceived;
	private readonly Action<TaskProblemSet>? _problemsPublished;
	private readonly Action<Exception> _reportFault;

	private ProblemMatchSession[] _sessions;
	private List<ProblemMatch> _cycle = [];
	private IReadOnlyList<ProblemMatch> _published = [];
	private bool _isCycleOpen;

	internal TaskOutputSession(
		string taskName,
		bool isBackground,
		IReadOnlyList<(ProblemMatcher Matcher, string? BaseDirectory)> matchers,
		Action<string>? outputLineReceived,
		Action<TaskProblemSet>? problemsPublished,
		Action<Exception> reportFault
	)
	{
		_taskName = taskName;
		_isBackground = isBackground;
		_matchers = matchers;
		_outputLineReceived = outputLineReceived;
		_problemsPublished = problemsPublished;
		_reportFault = reportFault;

		_sessions = CreateSessions();
		_isCycleOpen = !isBackground || matchers.Any(static entry => entry.Matcher.Background is { ActiveOnStart: true });
	}

	internal void HandleLine(string line)
	{
		lock (_gate)
		{
			if (_outputLineReceived is { } received)
				CallbackContainment.TryRun(() => received(line), _reportFault);

			if (_isBackground && HandleMarker(line))
				return;

			if (!_isCycleOpen)
				return;

			foreach (ProblemMatchSession session in _sessions)
			{
				if (session.HandleLine(line) is { } problem)
					_cycle.Add(problem);
			}
		}
	}

	/// <summary>
	/// Ends the run, which publishes the cycle of a task that is not a background task when its tool exited.
	/// </summary>
	/// <param name="exited">Whether the tool exited, and was not stopped by a cancellation.</param>
	/// <returns>The problems of the last set that the run published.</returns>
	internal IReadOnlyList<ProblemMatch> Complete(bool exited)
	{
		lock (_gate)
		{
			if (exited && !_isBackground && _isCycleOpen)
				Publish();

			_isCycleOpen = false;
			return _published;
		}
	}

	// A marker line starts or ends a cycle and holds no problem, so a line that matches one is read no further.
	private bool HandleMarker(string line)
	{
		bool isBegin = _matchers.Any(entry => entry.Matcher.Background is { } pair && IsMatch(pair.Begin, line));

		if (isBegin)
		{
			_cycle = [];
			_sessions = CreateSessions();
			_isCycleOpen = true;

			return true;
		}

		bool isEnd = _matchers.Any(entry => entry.Matcher.Background is { } pair && IsMatch(pair.End, line));

		if (!isEnd)
			return false;

		if (_isCycleOpen)
			Publish();

		_isCycleOpen = false;

		return true;
	}

	private void Publish()
	{
		_published = [.. _cycle];
		_cycle = [];

		if (_problemsPublished is not { } published)
			return;

		var set = new TaskProblemSet(_taskName, _published);
		CallbackContainment.TryRun(() => published(set), _reportFault);
	}

	private ProblemMatchSession[] CreateSessions() => [.. _matchers.Select(static entry => entry.Matcher.CreateSession(entry.BaseDirectory))];

	private static bool IsMatch(Regex regex, string line)
	{
		try
		{
			return regex.IsMatch(line);
		}
		catch (RegexMatchTimeoutException)
		{
			// A line that the expression cannot decide within its match timeout is no marker.
			return false;
		}
	}
}
