using System.Collections.Concurrent;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.Commands.Testing;

/// <summary>
/// A dispatcher over one dedicated thread that installs a synchronization context,
/// as a UI thread does: work queued from another thread runs on that thread, and a continuation that captured
/// the context resumes there.
/// </summary>
/// <remarks>
/// <see cref="RefusesWork"/> makes every later marshaled call fail the way a dispatcher
/// that is shutting down does, so a test can refuse the work of a run at a chosen point.
/// </remarks>
internal sealed class FakeThreadDispatcher : IUiDispatcher, IDisposable
{
	private readonly BlockingCollection<Action> _queue = [];
	private readonly Thread _thread;

	private int _marshaledCalls;

	public FakeThreadDispatcher()
	{
		_thread = new Thread(Pump) { IsBackground = true, Name = nameof(FakeThreadDispatcher) };
		_thread.Start();
	}

	/// <summary>The managed thread identifier of the dispatcher thread.</summary>
	public int ThreadId => _thread.ManagedThreadId;

	/// <summary>
	/// Whether a marshaled call fails with an <see cref="InvalidOperationException"/>, the way a dispatcher
	/// does while it shuts down.
	/// </summary>
	public bool RefusesWork { get; set; }

	/// <summary>
	/// Whether a marshaled call runs in the execution context of its caller, as a WPF dispatcher runs it, so a value
	/// that an <see cref="AsyncLocal{T}"/> holds reaches the call and a value the call sets stays inside it.
	/// </summary>
	/// <remarks>
	/// Without it, a call runs in the context of the dispatcher thread, and a value it sets stays on that thread for
	/// the calls after it.
	/// </remarks>
	public bool RunsInCallerContext { get; init; }

	/// <summary>
	/// The number of calls that were queued to the dispatcher thread, which excludes the calls that ran inline on it.
	/// </summary>
	public int MarshaledCalls => Volatile.Read(ref _marshaledCalls);

	public bool CheckAccess() => Environment.CurrentManagedThreadId == ThreadId;

	public void VerifyAccess()
	{
		if (!CheckAccess())
			throw new InvalidOperationException("The caller is not on the dispatcher thread.");
	}

	public void Invoke(Action callback) => InvokeAsync(callback).GetAwaiter().GetResult();

	public TResult Invoke<TResult>(Func<TResult> callback)
	{
		TResult result = default!;

		Invoke(() =>
		{
			result = callback();
		});

		return result;
	}

	public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(callback);

		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled(cancellationToken);

		if (CheckAccess())
		{
			try
			{
				callback();
				return Task.CompletedTask;
			}
			catch (Exception exception)
			{
				return Task.FromException(exception);
			}
		}

		return Enqueue(callback, cancellationToken);
	}

	public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal) => _ = Enqueue(callback);

	public IDisposable Schedule(TimeSpan delay, Action callback) => throw new NotSupportedException("The fake dispatcher keeps no timers.");

	/// <summary>
	/// Starts an asynchronous operation on the dispatcher thread and returns its task,
	/// which completes wherever the operation ends.
	/// </summary>
	/// <typeparam name="TResult">The result of the operation.</typeparam>
	/// <param name="operation">The operation to start on the dispatcher thread.</param>
	public Task<TResult> StartAsync<TResult>(Func<Task<TResult>> operation)
	{
		var completion = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		Post(async () =>
		{
			try
			{
				completion.SetResult(await operation());
			}
			catch (Exception exception)
			{
				completion.SetException(exception);
			}
		});

		return completion.Task;
	}

	public void Dispose()
	{
		_queue.CompleteAdding();
		_thread.Join(TimeSpan.FromSeconds(5.0));
	}

	// A token that is canceled while the call waits in the queue ends the task at once, and the thread skips the callback when it reaches it.
	private Task Enqueue(Action callback, CancellationToken cancellationToken = default)
	{
		if (RefusesWork)
			throw new InvalidOperationException("The dispatcher is shutting down.");

		Interlocked.Increment(ref _marshaledCalls);

		ExecutionContext? context = RunsInCallerContext ? ExecutionContext.Capture() : null;

		const int Pending = 0;
		const int Started = 1;
		const int Canceled = 2;

		var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		int state = Pending;

		// The call is claimed once, by the token or by the thread, so a token canceled while the callback runs ends nothing.
		CancellationTokenRegistration registration = cancellationToken.Register(
			() =>
			{
				if (Interlocked.CompareExchange(ref state, Canceled, Pending) == Pending)
					completion.TrySetCanceled(cancellationToken);
			}
		);

		// The token is that of the call, which must not stop the queue from taking the work that skips the callback.
		_queue.Add(
			() =>
			{
				try
				{
					if (cancellationToken.IsCancellationRequested)
					{
						if (Interlocked.CompareExchange(ref state, Canceled, Pending) == Pending)
							completion.TrySetCanceled(cancellationToken);
					}
					else if (Interlocked.CompareExchange(ref state, Started, Pending) == Pending)
					{
						if (context is null)
							callback();
						else
							ExecutionContext.Run(context, _ => callback(), state: null);

						completion.TrySetResult();
					}
				}
				catch (Exception exception)
				{
					completion.TrySetException(exception);
				}
				finally
				{
					registration.Dispose();
				}
			},

			CancellationToken.None
		);

		return completion.Task;
	}

	private void Pump()
	{
		SynchronizationContext.SetSynchronizationContext(new QueueSynchronizationContext(this));

		foreach (Action work in _queue.GetConsumingEnumerable())
			work();
	}

	private sealed class QueueSynchronizationContext(FakeThreadDispatcher owner) : SynchronizationContext
	{
		public override void Post(SendOrPostCallback d, object? state) => owner._queue.Add(() => d(state));
		public override SynchronizationContext CreateCopy() => this;
	}
}
