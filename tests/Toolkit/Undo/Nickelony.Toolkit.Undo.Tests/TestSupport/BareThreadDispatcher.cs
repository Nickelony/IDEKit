using System.Collections.Concurrent;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// The dispatcher of a host whose pump runs each callback as it comes, in the execution context of its own thread and not in
/// that of the caller.
/// </summary>
internal sealed class BareThreadDispatcher : IUiDispatcher, IDisposable
{
	private readonly BlockingCollection<Action> _queue = [];
	private readonly Thread _thread;

	public BareThreadDispatcher()
	{
		_thread = new Thread(() =>
		{
			foreach (Action callback in _queue.GetConsumingEnumerable())
				callback();
		})
		{
			IsBackground = true,
		};

		_thread.UnsafeStart();
	}

	public bool CheckAccess() => Thread.CurrentThread == _thread;

	public void VerifyAccess() => throw new NotSupportedException();

	public void Invoke(Action callback) => InvokeAsync(callback).GetAwaiter().GetResult();

	public TResult Invoke<TResult>(Func<TResult> callback) => throw new NotSupportedException();

	public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default)
	{
		TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_queue.Add(
			() =>
			{
				try
				{
					callback();
					done.SetResult();
				}
				catch (Exception exception)
				{
					done.SetException(exception);
				}
			},
			CancellationToken.None
		);

		return done.Task;
	}

	public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal) => _queue.Add(callback);

	public IDisposable Schedule(TimeSpan delay, Action callback) => throw new NotSupportedException();

	public void Dispose()
	{
		_queue.CompleteAdding();
		_thread.Join();
		_queue.Dispose();
	}
}
