using System.Diagnostics;

namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>A trace listener that keeps what the process writes to <see cref="Trace"/> for the time a test listens.</summary>
internal sealed class RecordingTraceListener : TraceListener
{
	private readonly object _sync = new();
	private readonly List<string> _messages = [];

	public IReadOnlyList<string> Messages
	{
		get
		{
			lock (_sync)
				return [.. _messages];
		}
	}

	/// <summary>Adds the listener to <see cref="Trace"/> and removes it again when the returned scope is disposed.</summary>
	public IDisposable Listen()
	{
		Trace.Listeners.Add(this);

		return new Scope(this);
	}

	public override void Write(string? message) => Add(message);

	public override void WriteLine(string? message) => Add(message);

	private void Add(string? message)
	{
		if (message is null)
			return;

		lock (_sync)
			_messages.Add(message);
	}

	private sealed class Scope(RecordingTraceListener listener) : IDisposable
	{
		public void Dispose() => Trace.Listeners.Remove(listener);
	}
}
