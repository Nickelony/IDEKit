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
/// A host that runs on its UI thread uses <see cref="FromCurrent"/>; one that marshals to a specific dispatcher passes it to the constructor
/// or to <see cref="From"/>. The adapter holds no state beyond the wrapped dispatcher and is safe to share.
/// </remarks>
public sealed class UiDispatcher : IUiDispatcher
{
	private readonly Dispatcher _dispatcher;

	/// <param name="dispatcher">The dispatcher to adapt; must not be <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dispatcher"/> is <see langword="null"/>.</exception>
	public UiDispatcher(Dispatcher dispatcher)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);
		_dispatcher = dispatcher;
	}

	/// <summary>An adapter over the current UI thread's dispatcher.</summary>
#if AVALONIAASYNCCOORDINATION
	public static UiDispatcher FromCurrent() => new(Dispatcher.UIThread);
#else
	public static UiDispatcher FromCurrent() => new(Dispatcher.CurrentDispatcher);
#endif

	/// <summary>Returns an adapter over the given dispatcher.</summary>
	/// <param name="dispatcher">The dispatcher to adapt; must not be <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dispatcher"/> is <see langword="null"/>.</exception>
	public static UiDispatcher From(Dispatcher dispatcher) => new(dispatcher);

	/// <inheritdoc/>
	public bool CheckAccess() => _dispatcher.CheckAccess();

	/// <inheritdoc/>
	public void VerifyAccess() => _dispatcher.VerifyAccess();

	/// <inheritdoc/>
	public void Invoke(Action callback)
	{
		ArgumentNullException.ThrowIfNull(callback);

		if (_dispatcher.CheckAccess())
			callback();
		else
			_dispatcher.Invoke(callback);
	}

	/// <inheritdoc/>
	public TResult Invoke<TResult>(Func<TResult> callback)
	{
		ArgumentNullException.ThrowIfNull(callback);
		return _dispatcher.CheckAccess() ? callback() : _dispatcher.Invoke(callback);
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

		private bool _isCompleted;

		internal ScheduledTimer(DispatcherTimer timer, Action callback)
		{
			_timer = timer;
			_callback = callback;
		}

		internal void HandleTick(object? sender, EventArgs e)
		{
			if (_isCompleted)
				return;

			_isCompleted = true;
			_timer.Stop();
			_timer.Tick -= HandleTick;
			_callback();
		}

		public void Dispose()
		{
			if (_isCompleted)
				return;

			_isCompleted = true;
			_timer.Stop();
			_timer.Tick -= HandleTick;
		}
	}
}
