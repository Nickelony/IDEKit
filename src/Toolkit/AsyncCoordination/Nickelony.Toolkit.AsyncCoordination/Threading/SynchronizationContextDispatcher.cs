namespace Nickelony.Toolkit.AsyncCoordination.Threading;

/// <summary>
/// An <see cref="IUiDispatcher"/> over the <see cref="SynchronizationContext"/> of the thread that creates it.
/// </summary>
/// <remarks>
/// <para>
/// A host uses it on a thread that has a pump but no WPF or Avalonia dispatcher,
/// such as a Windows Forms form, a console host with a pump, or a test. The dispatcher thread is the creating thread.
/// Its <see cref="SynchronizationContext.Current"/> carries the work to it, so when an <see langword="await"/>
/// on that thread resumes, its continuation returns through the same context, which must run what it receives
/// on the creating thread. A context that runs posted work on another thread, such as a pool-backed subclass,
/// makes <see cref="CheckAccess"/> report the wrong thread.
/// </para>
/// <para>
/// A context has one queue, so the priority of <see cref="Post"/> changes nothing. A context that rejects
/// a post because its thread is shutting down makes <see cref="Post"/>
/// and <see cref="Schedule"/> drop the callback without a fault, <see cref="InvokeAsync"/> return a canceled task,
/// and <see cref="Invoke"/> throw <see cref="OperationCanceledException"/>. A context that accepts a post
/// and never runs it leaves a task pending and a blocked <see cref="Invoke"/> waiting, because nothing reports a thread
/// that stopped pumping.
/// </para>
/// </remarks>
public sealed class SynchronizationContextDispatcher : IUiDispatcher
{
	private readonly SynchronizationContext _context;
	private readonly TimeProvider _timeProvider;
	private readonly int _threadId = Environment.CurrentManagedThreadId;

	/// <summary>Creates a dispatcher over the synchronization context of the calling thread.</summary>
	/// <param name="timeProvider">
	/// The source of the timers that delay a scheduled callback; the system clock when <see langword="null"/>.
	/// </param>
	/// <exception cref="InvalidOperationException">
	/// The creating thread has no <see cref="SynchronizationContext.Current"/>, or its context is the base
	/// <see cref="SynchronizationContext"/> type.
	/// </exception>
	/// <remarks>
	/// The base <see cref="SynchronizationContext"/> type posts to the thread pool, so a thread that has only that type
	/// has no thread to return to.
	/// </remarks>
	public SynchronizationContextDispatcher(TimeProvider? timeProvider = null)
	{
		_context = SynchronizationContext.Current ?? throw new InvalidOperationException(NoContextMessage);

		if (_context.GetType() == typeof(SynchronizationContext))
			throw new InvalidOperationException(NoContextMessage);

		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	// DedicatedThreadDispatcher passes a context that is not the thread's Current, so a post after disposal throws, and TryPost drops it.
	internal SynchronizationContextDispatcher(SynchronizationContext context, TimeProvider? timeProvider)
	{
		_context = context;
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	private static string NoContextMessage =>
		"A synchronization-context dispatcher belongs to the thread that creates it, and that thread needs a single-threaded synchronization context. "
		+ "Install the context of the UI toolkit or a pump of your own on that thread first; the base SynchronizationContext type posts to "
		+ "the thread pool and does not qualify.";

	/// <summary>Determines whether the calling thread is the thread that created the dispatcher.</summary>
	public bool CheckAccess() => Environment.CurrentManagedThreadId == _threadId;

	/// <summary>Verifies that the calling thread is the thread that created the dispatcher.</summary>
	/// <exception cref="InvalidOperationException">
	/// The calling thread is not the thread that created the dispatcher.
	/// </exception>
	public void VerifyAccess()
	{
		if (!CheckAccess())
			throw new InvalidOperationException("The calling thread cannot use this object because the dispatcher thread owns it.");
	}

	/// <inheritdoc/>
	public void Invoke(Action callback)
	{
		ArgumentNullException.ThrowIfNull(callback);

		_ = Invoke<object?>(() =>
		{
			callback();
			return null;
		});
	}

	/// <inheritdoc/>
	/// <exception cref="OperationCanceledException">
	/// The context rejected the post, so the callback never ran.
	/// </exception>
	/// <remarks>
	/// From another thread, the call posts the callback and waits for it, so the callback runs
	/// on the dispatcher thread. A failure of the callback is rethrown on the calling thread.
	/// </remarks>
	public TResult Invoke<TResult>(Func<TResult> callback)
	{
		ArgumentNullException.ThrowIfNull(callback);

		if (CheckAccess())
			return callback();

		return MarshalAsync(callback).GetAwaiter().GetResult();
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A failure of the callback faults the returned task. The task is canceled when the context rejects the post,
	/// because the dispatcher thread is shutting down and the callback never runs, and when the token is canceled before
	/// the callback runs: a queued call ends at once and its callback is skipped when the thread reaches it.
	/// </remarks>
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

		return MarshalAsync(
			() =>
			{
				callback();
				return true;
			},

			cancellationToken
		);
	}

	/// <inheritdoc/>
	public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal)
	{
		ArgumentNullException.ThrowIfNull(callback);
		_ = TryPost(_context, callback);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The delay waits on a timer of the time provider, which fires on a pool thread, and the callback then posts
	/// to the dispatcher thread. A handle that is disposed before the callback ran cancels it, even when the timer
	/// already fired.
	/// </remarks>
	public IDisposable Schedule(TimeSpan delay, Action callback)
	{
		ArgumentNullException.ThrowIfNull(callback);
		ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);

		return new ScheduledCallback(timeProvider: _timeProvider, context: _context, delay, callback);
	}

	// A canceled token ends the task at once, and the callback is skipped when the thread reaches it, so a caller that abandons a call
	// does not wait for a busy dispatcher thread. The call is claimed once, by the token or by the thread, so a token that is canceled while
	// the callback runs ends nothing and the task takes the result or the fault of the callback.
	private Task<TResult> MarshalAsync<TResult>(Func<TResult> callback, CancellationToken cancellationToken = default)
	{
		const int Pending = 0;
		const int Started = 1;
		const int Canceled = 2;

		var completion = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		int state = Pending;

		CancellationTokenRegistration registration = cancellationToken.Register(
			() =>
			{
				if (Interlocked.CompareExchange(ref state, Canceled, Pending) == Pending)
					completion.TrySetCanceled(cancellationToken);
			}
		);

		bool posted = TryPost(
			_context,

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
						completion.TrySetResult(callback());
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
			}
		);

		if (!posted)
		{
			registration.Dispose();
			completion.TrySetCanceled(CancellationToken.None);
		}

		return completion.Task;
	}

	// A fault must not escape the thread that posts: the callers include a timer thread.
	private static bool TryPost(SynchronizationContext context, Action callback)
	{
		try
		{
			context.Post(_ => callback(), state: null);
			return true;
		}
		catch (Exception)
		{
			// The dispatcher thread is shutting down, so the callback has no thread to run on.
			return false;
		}
	}

	private sealed class ScheduledCallback : IDisposable
	{
		private readonly SynchronizationContext _context;
		private readonly Action _callback;
		private readonly ITimer _timer;

		private int _isCanceled;

		internal ScheduledCallback(TimeProvider timeProvider, SynchronizationContext context, TimeSpan delay, Action callback)
		{
			_context = context;
			_callback = callback;

			_timer = timeProvider.CreateTimer(callback: _ => Post(), state: null, dueTime: delay, period: Timeout.InfiniteTimeSpan);
		}

		public void Dispose()
		{
			Volatile.Write(ref _isCanceled, 1);
			_timer.Dispose();
		}

		private void Post() => _ = TryPost(_context, Run);

		private void Run()
		{
			if (Volatile.Read(ref _isCanceled) == 0)
				_callback();
		}
	}
}
