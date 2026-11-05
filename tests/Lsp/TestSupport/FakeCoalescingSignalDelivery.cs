namespace Nickelony.Lsp.Testing;

/// <summary>
/// Delivers a signal the way the client does: on the thread pool, one handler call at a time, with the requests raised while a call is queued
/// or running collapsed into one more call.
/// </summary>
/// <param name="deliver">Calls the handlers of the signal.</param>
/// <remarks>
/// The stateful client double raises its signals on the calling thread, so a provider test sees neither the thread hop nor the coalescing.
/// <see cref="HoldNextDelivery"/> parks the drain before it takes the pending request, so a test can raise a burst that is certain to collapse.
/// </remarks>
internal sealed class FakeCoalescingSignalDelivery(Action deliver)
{
	private readonly object _syncRoot = new();

	private TaskCompletionSource _idle = CreateCompleted();
	private TaskCompletionSource? _hold;
	private Exception? _failure;

	private int _raiseCount;
	private int _deliveryCount;

	private bool _pending;
	private bool _draining;

	/// <summary>The number of requests raised, whether or not they collapsed into another.</summary>
	public int RaiseCount
	{
		get
		{
			lock (_syncRoot)
				return _raiseCount;
		}
	}

	/// <summary>The number of handler calls made.</summary>
	public int DeliveryCount
	{
		get
		{
			lock (_syncRoot)
				return _deliveryCount;
		}
	}

	/// <summary>The exception a handler call threw last, or <see langword="null"/> when none did.</summary>
	public Exception? Failure
	{
		get
		{
			lock (_syncRoot)
				return _failure;
		}
	}

	/// <summary>Raises a request: it is delivered on a pool thread, or folded into the delivery that is already pending.</summary>
	public void Raise()
	{
		lock (_syncRoot)
		{
			_raiseCount++;
			_pending = true;

			if (_draining)
				return;

			_draining = true;
			_idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		}

		ThreadPool.QueueUserWorkItem(static state => ((FakeCoalescingSignalDelivery)state!).Drain(), this, preferLocal: false);
	}

	/// <summary>Parks the next delivery before it takes the pending request, until <see cref="ReleaseHeldDelivery"/>.</summary>
	public void HoldNextDelivery()
	{
		lock (_syncRoot)
			_hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
	}

	/// <summary>Lets the parked delivery go on.</summary>
	public void ReleaseHeldDelivery()
	{
		TaskCompletionSource? hold;

		lock (_syncRoot)
		{
			hold = _hold;
			_hold = null;
		}

		hold?.TrySetResult();
	}

	/// <summary>Returns a task that completes once no request is pending and no handler call is running.</summary>
	/// <returns>The task, which is already complete when the delivery is idle.</returns>
	public Task WhenIdleAsync()
	{
		lock (_syncRoot)
			return _idle.Task;
	}

	private void Drain()
	{
		while (true)
		{
			TaskCompletionSource? hold;

			lock (_syncRoot)
				hold = _hold;

			hold?.Task.GetAwaiter().GetResult();

			lock (_syncRoot)
			{
				if (!_pending)
				{
					_draining = false;
					_idle.TrySetResult();

					return;
				}

				_pending = false;
				_deliveryCount++;
			}

			try
			{
				deliver();
			}
			catch (Exception exception)
			{
				lock (_syncRoot)
					_failure = exception;
			}
		}
	}

	private static TaskCompletionSource CreateCompleted()
	{
		var completed = new TaskCompletionSource();
		completed.SetResult();

		return completed;
	}
}
