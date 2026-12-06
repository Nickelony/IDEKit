using System.Collections.Concurrent;

namespace Nickelony.Toolkit.TreeList.Files.Tests;

/// <summary>
/// A synchronization context that queues what it is posted, which the test thread runs when it chooses, so a test can tell
/// the context that a continuation resumed on from a pool thread.
/// </summary>
internal sealed class FakeSynchronizationContext : SynchronizationContext
{
	private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _posted = new();

	public override void Post(SendOrPostCallback d, object? state) => _posted.Enqueue((d, state));

	/// <summary>Runs the oldest posted callback on the calling thread.</summary>
	/// <returns><see langword="false"/> when nothing was posted.</returns>
	public bool RunPending()
	{
		if (!_posted.TryDequeue(out (SendOrPostCallback Callback, object? State) item))
			return false;

		item.Callback(item.State);

		return true;
	}

	/// <summary>
	/// Runs <paramref name="start"/> with this context installed on the calling thread, runs what it posts until its task
	/// completes, and returns the result.
	/// </summary>
	public T Run<T>(Func<Task<T>> start)
	{
		SynchronizationContext? previous = Current;

		SetSynchronizationContext(this);

		try
		{
			Task<T> running = start();

			while (!running.IsCompleted)
			{
				if (!RunPending())
					Thread.Sleep(1);
			}

			return running.GetAwaiter().GetResult();
		}
		finally
		{
			SetSynchronizationContext(previous);
		}
	}
}
