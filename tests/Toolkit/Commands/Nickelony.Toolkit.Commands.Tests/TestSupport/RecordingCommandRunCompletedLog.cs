namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>
/// Subscribes to <see cref="CommandRunner.CommandRunCompleted"/> and records each event with the thread it was raised
/// on.
/// </summary>
internal sealed class RecordingCommandRunCompletedLog
{
	private readonly object _sync = new();
	private readonly List<Entry> _entries = [];

	public RecordingCommandRunCompletedLog(CommandRunner runner) => runner.CommandRunCompleted += Record;

	public IReadOnlyList<Entry> Entries
	{
		get
		{
			lock (_sync)
				return [.. _entries];
		}
	}

	/// <summary>Waits until the log holds at least <paramref name="count"/> entries.</summary>
	public Task WaitForAsync(int count) =>
		TestPolling.UntilAsync(() => Entries.Count >= count, TestPolling.DefaultTimeout, $"The runner raised fewer than {count} CommandRunCompleted events.");

	private void Record(object? sender, CommandRunCompletedEventArgs e)
	{
		lock (_sync)
			_entries.Add(new Entry(sender, Request: e.Request, Result: e.Result, ThreadId: Environment.CurrentManagedThreadId));
	}

	public sealed record Entry(object? Sender, CommandRunRequest Request, CommandRunResult Result, int ThreadId);
}
