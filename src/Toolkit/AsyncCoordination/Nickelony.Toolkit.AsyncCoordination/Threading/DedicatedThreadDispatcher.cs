using System.Collections.Concurrent;

namespace Nickelony.Toolkit.AsyncCoordination.Threading;

/// <summary>
/// An <see cref="IUiDispatcher"/> that owns a thread of its own, for a console host or a test that drives a component
/// and has no thread with a pump to marshal to.
/// </summary>
/// <remarks>
/// <para>
/// The thread runs the work that <see cref="Post"/>, <see cref="Invoke"/>,
/// <see cref="InvokeAsync"/> and <see cref="Schedule"/> queue, one item at a time in the order it arrives,
/// and its <see cref="SynchronizationContext.Current"/> carries the continuation of an <see langword="await"/>
/// that resumes there back to it. A callback that <see cref="Post"/> or <see cref="Schedule"/>
/// queues and that throws is not contained: the exception ends the thread and the process, as an unhandled
/// exception of a UI thread does, so work that must survive a failure runs through <c>CallbackContainment</c>.
/// An exception of an <see cref="Invoke(Action)"/> callback reaches its caller instead.
/// </para>
/// <para>
/// Queued work runs in the execution context of the code that queued it, as WPF and Avalonia run it, so it reads each
/// <see cref="AsyncLocal{T}"/> of that code, and what it sets ends with it. Code that suppressed the flow of its execution
/// context brings none along.
/// </para>
/// <para>
/// After <see cref="Dispose"/>, the dispatcher refuses work as <see cref="Dispose"/> describes.
/// </para>
/// </remarks>
public sealed class DedicatedThreadDispatcher : IUiDispatcher, IDisposable
{
	private static readonly TimeSpan s_joinTimeout = TimeSpan.FromSeconds(5.0);

	private readonly BlockingCollection<Action> _queue = [];
	private readonly Thread _thread;
	private readonly SynchronizationContextDispatcher _dispatcher;

	private int _isDisposed;

	/// <summary>Creates a dispatcher and starts its thread.</summary>
	/// <param name="threadName">
	/// The name of the thread, which a debugger shows, or <see langword="null"/> for the type name.
	/// </param>
	/// <param name="timeProvider">
	/// The source of the timers that delay a scheduled callback; the system clock when <see langword="null"/>.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="threadName"/> is empty.</exception>
	/// <exception cref="InvalidOperationException">
	/// The dispatcher thread could not start or could not create its dispatcher.
	/// </exception>
	/// <remarks>
	/// The thread is a background thread, so a host that forgets <see cref="Dispose"/> does not keep the process alive.
	/// The constructor returns after the thread is ready to run work.
	/// </remarks>
	public DedicatedThreadDispatcher(string? threadName = null, TimeProvider? timeProvider = null)
	{
		if (threadName is { Length: 0 })
			throw new ArgumentException("The thread name must not be empty.", nameof(threadName));

		SynchronizationContextDispatcher? created = null;
		Exception? failure = null;

		using var ready = new ManualResetEventSlim();

		_thread = new Thread(() =>
		{
			SynchronizationContext.SetSynchronizationContext(new QueueSynchronizationContext(this, dropsAfterDisposal: true));

			try
			{
				created = new SynchronizationContextDispatcher(new QueueSynchronizationContext(this, dropsAfterDisposal: false), timeProvider);
			}
			catch (Exception exception)
			{
				failure = exception;
			}
			finally
			{
				ready.Set();
			}

			if (failure is null)
				Pump();
		})
		{
			IsBackground = true,
			Name = threadName ?? nameof(DedicatedThreadDispatcher),
		};

		_thread.Start();
		ready.Wait();

		if (failure is not null)
			throw new InvalidOperationException("The dispatcher thread could not start.", failure);

		_dispatcher = created ?? throw new InvalidOperationException("The dispatcher thread did not create its dispatcher.");
	}

	/// <summary>Determines whether the calling thread is the thread of the dispatcher.</summary>
	public bool CheckAccess() => _dispatcher.CheckAccess();

	/// <inheritdoc/>
	public void VerifyAccess() => _dispatcher.VerifyAccess();

	/// <inheritdoc/>
	public void Invoke(Action callback) => _dispatcher.Invoke(callback);

	/// <inheritdoc/>
	public TResult Invoke<TResult>(Func<TResult> callback) => _dispatcher.Invoke(callback);

	/// <inheritdoc/>
	public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default) => _dispatcher.InvokeAsync(callback, cancellationToken);

	/// <inheritdoc/>
	/// <remarks>
	/// The thread has one queue, so the priority changes nothing.
	/// </remarks>
	public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal) => _dispatcher.Post(callback, priority);

	/// <inheritdoc/>
	public IDisposable Schedule(TimeSpan delay, Action callback) => _dispatcher.Schedule(delay, callback);

	/// <summary>
	/// Stops the thread after it ran the work queued before the call, and waits up to five seconds for it to end.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The call is idempotent. Called on the dispatcher thread by a callback, it stops the thread
	/// without waiting for itself, and the callback returns first. The wait for another thread ends after five seconds,
	/// so work that never returns does not hang the caller.
	/// </para>
	/// <para>
	/// From then on, <see cref="Post"/> and <see cref="Schedule"/>
	/// drop the callback without a fault, <see cref="InvokeAsync"/> returns a canceled task,
	/// and <see cref="Invoke"/> throws <see cref="OperationCanceledException"/>, as <see cref="IUiDispatcher"/> allows.
	/// A scheduled callback whose delay ends after the disposal is dropped the same way, and so is the continuation
	/// of an <see langword="await"/> that completes after the disposal, so the rest of that method never runs.
	/// </para>
	/// </remarks>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
			return;

		_queue.CompleteAdding();

		if (!CheckAccess())
			_ = _thread.Join(s_joinTimeout);
	}

	private void Pump()
	{
		try
		{
			foreach (Action work in _queue.GetConsumingEnumerable())
				work();
		}
		finally
		{
			_queue.Dispose();
		}
	}

	// Adding after CompleteAdding throws InvalidOperationException, and adding after the queue is disposed throws ObjectDisposedException,
	// which derives from it. The dispatcher's own context lets that exception out, and the dispatcher reads it as a thread that is shutting down:
	// Post and Schedule drop the callback, InvokeAsync returns a canceled task, and Invoke throws. An await's context drops the continuation
	// instead, because the runtime rethrows a fault of a continuation's post on the thread pool, which ends the process.
	private sealed class QueueSynchronizationContext(DedicatedThreadDispatcher owner, bool dropsAfterDisposal) : SynchronizationContext
	{
		public override void Post(SendOrPostCallback d, object? state)
		{
			if (!dropsAfterDisposal)
			{
				owner._queue.Add(InFlowOfCaller(d, state));
				return;
			}

			try
			{
				owner._queue.Add(InFlowOfCaller(d, state));
			}
			catch (InvalidOperationException)
			{
				// The thread is stopping, so the continuation has no thread to resume on.
			}
		}

		public override void Send(SendOrPostCallback d, object? state)
		{
			if (owner._thread == Thread.CurrentThread)
			{
				d(state);
				return;
			}

			using var done = new ManualResetEventSlim();
			Exception? failure = null;

			Action work = InFlowOfCaller(d, state);

			owner._queue.Add(() =>
			{
				try
				{
					work();
				}
				catch (Exception exception)
				{
					failure = exception;
				}
				finally
				{
					done.Set();
				}
			});

			done.Wait();

			if (failure is not null)
				throw new InvalidOperationException("The sent callback failed.", failure);
		}

		public override SynchronizationContext CreateCopy() => this;

		// A caller that suppressed the flow has no context to give, so its work runs in the one of the thread.
		private static Action InFlowOfCaller(SendOrPostCallback callback, object? state) => ExecutionContext.Capture() is { } context
			? () => ExecutionContext.Run(context, new ContextCallback(callback), state)
			: () => callback(state);
	}
}
