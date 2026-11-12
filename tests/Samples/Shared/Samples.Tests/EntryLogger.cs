using Microsoft.Extensions.Logging;
#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>A logger that keeps the formatted message of every entry, from any thread.</summary>
internal sealed class EntryLogger : ILogger
{
	private readonly object _syncRoot = new();
	private readonly List<string> _messages = [];

	/// <summary>The messages in the order they were logged.</summary>
	public IReadOnlyList<string> Messages
	{
		get
		{
			lock (_syncRoot)
				return [.. _messages];
		}
	}

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
	{
		return null;
	}

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		lock (_syncRoot)
			_messages.Add(formatter(state, exception));
	}
}
