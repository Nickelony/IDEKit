using System.Runtime.CompilerServices;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIAASYNCCOORDINATION
using Avalonia.Threading;
#else
using System.Windows.Threading;
#endif

#if AVALONIAASYNCCOORDINATION

namespace Nickelony.Toolkit.AsyncCoordination.Avalonia;

#else

namespace Nickelony.Toolkit.AsyncCoordination.Wpf;

#endif

/// <summary>Adapts the <see cref="Dispatcher"/> of the UI toolkit to the toolkit-neutral <see cref="IUiDispatcher"/> interface.</summary>
/// <remarks>
/// A host that runs on its UI thread uses <see cref="FromCurrent"/>; one that marshals to a specific dispatcher passes it to <see cref="From"/>.
/// The adapter holds no state beyond the wrapped dispatcher and is safe to share.
/// </remarks>
public sealed class UiDispatcher : IUiDispatcher
{
	private const string DispatcherShutDownMessage = "The dispatcher has shut down, so the callback never ran.";

	private readonly Dispatcher _dispatcher;

	private UiDispatcher(Dispatcher dispatcher) => _dispatcher = dispatcher;

#if AVALONIAASYNCCOORDINATION
	/// <summary>An adapter over the current UI thread's dispatcher.</summary>
	public static UiDispatcher FromCurrent() => new(Dispatcher.UIThread);
#else
	/// <summary>An adapter over the dispatcher of the calling thread.</summary>
	/// <exception cref="InvalidOperationException">The calling thread is a thread-pool thread that owns no dispatcher.</exception>
	/// <remarks>
	/// Call it on the UI thread. A thread-pool thread that owns no dispatcher would get a new one that nothing pumps, so a call marshaled to it
	/// would wait forever; it is refused instead, and a host that composes off the UI thread passes the dispatcher to <see cref="From"/>.
	/// </remarks>
	public static UiDispatcher FromCurrent()
	{
		Dispatcher? existing = Dispatcher.FromThread(Thread.CurrentThread);

		if (existing is null && Thread.CurrentThread.IsThreadPoolThread)
			throw new InvalidOperationException(NotOnTheUiThreadMessage);

		return new UiDispatcher(existing ?? Dispatcher.CurrentDispatcher);
	}

	private static string NotOnTheUiThreadMessage =>
		"FromCurrent adapts the dispatcher of the calling thread, and this thread-pool thread owns none. "
		+ "Call FromCurrent on the UI thread, or pass the dispatcher of the UI thread to From.";
#endif

	/// <summary>Returns an adapter over the given dispatcher.</summary>
	/// <param name="dispatcher">The dispatcher to adapt; must not be <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dispatcher"/> is <see langword="null"/>.</exception>
	public static UiDispatcher From(Dispatcher dispatcher)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);
		return new UiDispatcher(dispatcher);
	}

	/// <inheritdoc/>
	public bool CheckAccess() => _dispatcher.CheckAccess();

	/// <inheritdoc/>
	public void VerifyAccess() => _dispatcher.VerifyAccess();

	/// <inheritdoc/>
	public void Invoke(Action callback)
	{
		ArgumentNullException.ThrowIfNull(callback);

		if (_dispatcher.CheckAccess())
		{
			callback();
			return;
		}

		bool ran = false;

		_dispatcher.Invoke(() =>
		{
			ran = true;
			callback();
		});

		// A dispatcher that has shut down can return without running the callback, which must not read as success.
		if (!ran)
			throw new OperationCanceledException(DispatcherShutDownMessage);
	}

	/// <inheritdoc/>
	public TResult Invoke<TResult>(Func<TResult> callback)
	{
		ArgumentNullException.ThrowIfNull(callback);

		if (_dispatcher.CheckAccess())
			return callback();

		bool ran = false;
		var result = new StrongBox<TResult>();

		_dispatcher.Invoke(() =>
		{
			ran = true;
			result.Value = callback();
		});

		if (!ran)
			throw new OperationCanceledException(DispatcherShutDownMessage);

		return result.Value;
	}

	/// <inheritdoc/>
	public Task InvokeAsync(Action callback)
	{
		ArgumentNullException.ThrowIfNull(callback);
		return InvokeCoreAsync(callback);
	}

	/// <inheritdoc/>
	public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal)
	{
		ArgumentNullException.ThrowIfNull(callback);

#if AVALONIAASYNCCOORDINATION
		_dispatcher.Post(callback, ToDispatcherPriority(priority));
#else
		_dispatcher.BeginInvoke(ToDispatcherPriority(priority), callback);
#endif
	}

	/// <inheritdoc/>
	public IDisposable Schedule(TimeSpan delay, Action callback)
	{
		ArgumentNullException.ThrowIfNull(callback);
		ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);

#if AVALONIAASYNCCOORDINATION
		var timer = new DispatcherTimer(delay, DispatcherPriority.Background, _dispatcher);
#else
		var timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = delay };
#endif
		var handle = new ScheduledTimer(timer, callback);

		timer.Tick += handle.HandleTick;
		timer.Start();

		return handle;
	}

	// The guard runs before this async method, so a null callback throws at the call instead of faulting the returned task.
	private async Task InvokeCoreAsync(Action callback)
	{
		if (_dispatcher.CheckAccess())
		{
			callback();
			return;
		}

#if AVALONIAASYNCCOORDINATION
		await _dispatcher.InvokeAsync(callback).GetTask().ConfigureAwait(false);
#else
		await _dispatcher.InvokeAsync(callback).Task.ConfigureAwait(false);
#endif
	}

	private static DispatcherPriority ToDispatcherPriority(UiDispatcherPriority priority)
	{
		return priority switch
		{
			UiDispatcherPriority.Background => DispatcherPriority.Background,
			UiDispatcherPriority.ContextIdle => DispatcherPriority.ContextIdle,
			UiDispatcherPriority.Render => DispatcherPriority.Render,
			_ => DispatcherPriority.Normal,
		};
	}

	/// <summary>Owns a one-shot timer: it fires the callback once and cancels on disposal.</summary>
	private sealed class ScheduledTimer : IDisposable
	{
		private readonly DispatcherTimer _timer;
		private readonly Action _callback;

		private int _completed;

		internal ScheduledTimer(DispatcherTimer timer, Action callback)
		{
			_timer = timer;
			_callback = callback;
		}

		internal void HandleTick(object? sender, EventArgs e)
		{
			if (Interlocked.Exchange(ref _completed, 1) != 0)
				return;

			_timer.Stop();
			_timer.Tick -= HandleTick;
			_callback();
		}

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _completed, 1) != 0)
				return;

			_timer.Stop();
			_timer.Tick -= HandleTick;
		}
	}
}
