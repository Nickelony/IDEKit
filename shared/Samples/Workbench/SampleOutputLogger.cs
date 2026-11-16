using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Samples;

/// <summary>
/// Writes the warnings and the errors that the libraries log to the Output tab, and passes every entry
/// on to another logger.
/// </summary>
/// <remarks>
/// A library logs from any thread, so the line reaches the tab on the UI thread,
/// where the window reads it. Every line is posted, even one logged on the UI thread, so the lines reach the tab
/// in the order they were logged. A lower level is for the other logger alone, because the tab is read by a person
/// and a trace line would bury what failed.
/// </remarks>
internal sealed class SampleOutputLogger : ILogger
{
	private readonly ILogger _inner;
	private readonly SampleOutputLog _output;
	private readonly IUiDispatcher _dispatcher;

	/// <param name="inner">Receives every entry, whatever its level.</param>
	/// <param name="output">The text of the Output tab, which receives the warnings and the errors.</param>
	/// <param name="dispatcher">Brings a line from the thread that logged it to the UI thread.</param>
	internal SampleOutputLogger(ILogger inner, SampleOutputLog output, IUiDispatcher dispatcher)
	{
		_inner = inner;
		_output = output;
		_dispatcher = dispatcher;
	}

	IDisposable? ILogger.BeginScope<TState>(TState state) => _inner.BeginScope(state);

	bool ILogger.IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Warning and not LogLevel.None || _inner.IsEnabled(logLevel);

	void ILogger.Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		_inner.Log(logLevel, eventId, state, exception, formatter);

		if (logLevel is < LogLevel.Warning or LogLevel.None)
			return;

		string label = logLevel >= LogLevel.Error ? "error" : "warning";
		string detail = exception is null ? string.Empty : $" ({exception.GetType().Name}: {exception.Message})";
		string line = $"{label}: {formatter(state, exception)}{detail}";

		_dispatcher.Post(() => _output.Append(line, reveal: false));
	}
}
