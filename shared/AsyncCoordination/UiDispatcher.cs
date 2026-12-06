using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIA
using Avalonia.Threading;

namespace Nickelony.Toolkit.AsyncCoordination.Avalonia;

#else
using System.Windows.Threading;

namespace Nickelony.Toolkit.AsyncCoordination.Wpf;

#endif // AVALONIA

/// <summary>
/// Adapts the <see cref="Dispatcher"/> of the UI framework to the UI-framework-neutral
/// <see cref="IUiDispatcher"/> interface.
/// </summary>
/// <remarks>
/// <para>
/// A host that runs on its UI thread uses <see cref="FromCurrent"/>; one that marshals to a specific dispatcher passes
/// it to <see cref="From"/>. The adapter holds no state beyond the wrapped dispatcher and is safe to share.
/// </para>
/// <para>
/// <see cref="FromCurrent"/> differs between Avalonia and WPF off the UI thread. On Avalonia it returns the adapter of the UI-thread
/// dispatcher (<c>Dispatcher.UIThread</c>) from any thread, so it never throws. On WPF it adapts the dispatcher of the calling
/// thread, and a thread-pool thread that owns none is refused with an <see cref="InvalidOperationException"/>, because a new
/// dispatcher that nothing pumps would make a marshaled call wait forever. A host that composes off the UI thread passes the
/// dispatcher of the UI thread to <see cref="From"/> on either engine.
/// </para>
/// </remarks>
[SuppressMessage(
	"ApiDesign",
	"RS0026:Do not add multiple public overloads with optional parameters",
	Justification = "A call binds by the shape of its callback, and each overload forwards to its own framework overload, so neither calls the other."
)]
public sealed class UiDispatcher : IUiDispatcher
{
	private const string DispatcherShutDownMessage = "The dispatcher has shut down, so the callback never ran.";

	private readonly Dispatcher _dispatcher;

	private UiDispatcher(Dispatcher dispatcher) => _dispatcher = dispatcher;

#if AVALONIA
	/// <summary>Returns an adapter over the dispatcher of the UI thread, whichever thread calls.</summary>
	public static UiDispatcher FromCurrent() => new(Dispatcher.UIThread);
#else
	/// <summary>Returns an adapter over the dispatcher of the calling thread.</summary>
	/// <exception cref="InvalidOperationException">
	/// The calling thread is a thread-pool thread that owns no dispatcher.
	/// </exception>
	/// <remarks>
	/// Call it on the UI thread. A thread-pool thread that owns no dispatcher would get a new one that nothing pumps,
	/// so a call marshaled to it would wait forever; it is refused instead, and a host that composes off the UI thread
	/// passes the dispatcher to <see cref="From"/>.
	/// </remarks>
	public static UiDispatcher FromCurrent()
	{
		var existing = Dispatcher.FromThread(Thread.CurrentThread);

		if (existing is null && Thread.CurrentThread.IsThreadPoolThread)
			throw new InvalidOperationException(NotOnTheUiThreadMessage);

		return new UiDispatcher(existing ?? Dispatcher.CurrentDispatcher);
	}

	private static string NotOnTheUiThreadMessage =>
		"FromCurrent adapts the dispatcher of the calling thread, and this thread-pool thread owns none. "
		+ "Call FromCurrent on the UI thread, or pass the dispatcher of the UI thread to From.";
#endif // AVALONIA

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

		TResult result = _dispatcher.Invoke(() =>
		{
			ran = true;
			return callback();
		});

		if (!ran)
			throw new OperationCanceledException(DispatcherShutDownMessage);

		return result;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A token that is canceled before the callback runs skips it, also when the caller is on the dispatcher thread. A
	/// queued call is canceled through the operation of the framework dispatcher, so the task ends at once.
	/// </remarks>
	public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(callback);
		return InvokeCoreAsync(callback, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The call goes through the result-returning <c>InvokeAsync</c> of the framework dispatcher, so the callback runs once
	/// and its value reaches the task. A token that is canceled before the callback runs skips it.
	/// </remarks>
	public Task<TResult> InvokeAsync<TResult>(Func<TResult> callback, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(callback);
		return InvokeCoreAsync(callback, cancellationToken);
	}

	/// <inheritdoc/>
	public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal)
	{
		ArgumentNullException.ThrowIfNull(callback);

#if AVALONIA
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

#if AVALONIA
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
	private async Task InvokeCoreAsync(Action callback, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (_dispatcher.CheckAccess())
		{
			callback();
			return;
		}

#if AVALONIA
		await _dispatcher.InvokeAsync(callback, DispatcherPriority.Normal, cancellationToken).GetTask().ConfigureAwait(false);
#else
		await _dispatcher.InvokeAsync(callback, DispatcherPriority.Normal, cancellationToken).Task.ConfigureAwait(false);
#endif
	}

	private async Task<TResult> InvokeCoreAsync<TResult>(Func<TResult> callback, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (_dispatcher.CheckAccess())
			return callback();

#if AVALONIA
		return await _dispatcher.InvokeAsync(callback, DispatcherPriority.Normal, cancellationToken).GetTask().ConfigureAwait(false);
#else
		return await _dispatcher.InvokeAsync(callback, DispatcherPriority.Normal, cancellationToken).Task.ConfigureAwait(false);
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
