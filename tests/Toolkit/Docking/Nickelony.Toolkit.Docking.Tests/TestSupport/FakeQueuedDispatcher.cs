using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.Docking.Tests;

/// <summary>
/// A dispatcher on the test thread that queues posted work until a test pumps it, so a test can leave a posted
/// call pending.
/// </summary>
internal sealed class FakeQueuedDispatcher : IUiDispatcher
{
	private readonly Queue<Action> _queue = new();

	/// <summary>The number of posted calls that have not run.</summary>
	public int QueuedCount => _queue.Count;

	/// <summary>Runs the posted calls, including the ones that a call posts while it runs.</summary>
	public void Pump()
	{
		while (_queue.Count > 0)
			_queue.Dequeue()();
	}

	public bool CheckAccess() => true;

	public void VerifyAccess() { }

	public void Invoke(Action callback) => callback();

	public TResult Invoke<TResult>(Func<TResult> callback) => callback();

	public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default)
	{
		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled(cancellationToken);

		callback();
		return Task.CompletedTask;
	}

	public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal) => _queue.Enqueue(callback);

	public IDisposable Schedule(TimeSpan delay, Action callback) => throw new NotSupportedException("The queued dispatcher keeps no timers.");
}
