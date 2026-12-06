using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.Toolkit.OperationTracking;

/// <summary>
/// The code that runs an operation holds this handle to report its progress, to observe a cancel request and to end it.
/// </summary>
/// <remarks>
/// <para>
/// An operation ends once: the first of <see cref="Complete"/>, <see cref="Fail"/>,
/// <see cref="Cancel"/> and <see cref="Dispose"/> sets
/// the final state, and every later call, a <see cref="Report"/> included, changes nothing. A handle that is disposed
/// while its operation still runs ends it as <see cref="OperationState.Canceled"/> when a cancel was requested,
/// and as <see cref="OperationState.Failed"/> otherwise, so code that throws before it ends the operation never leaves
/// it running.
/// </para>
/// <para>
/// Every member is safe to call from any thread.
/// </para>
/// </remarks>
public sealed class OperationHandle : IDisposable
{
	private readonly OperationTracker _tracker;
	private readonly string _title;
	private readonly bool _isCancelable;
	private readonly CancellationTokenSource? _cancellation;

	private OperationState _state = OperationState.Running;
	private double? _fraction;
	private string? _message;

	internal OperationHandle(OperationTracker tracker, long id, string title, bool isCancelable)
	{
		_tracker = tracker;
		_title = title;
		_isCancelable = isCancelable;
		_cancellation = isCancelable ? new CancellationTokenSource() : null;

		Id = id;
		Token = _cancellation?.Token ?? CancellationToken.None;
	}

	/// <summary>The identifier of the operation, which <see cref="OperationTracker.RequestCancel"/> takes.</summary>
	public long Id { get; }

	/// <summary>
	/// The token that a cancel request cancels, or <see cref="CancellationToken.None"/> for an operation
	/// that is not cancelable.
	/// </summary>
	/// <remarks>
	/// The code that runs the operation observes the token and then calls <see cref="Cancel"/>: the request only asks,
	/// and the operation stays running until its code ends it.
	/// </remarks>
	public CancellationToken Token { get; }

	/// <summary>Reports the progress of the running operation.</summary>
	/// <param name="fraction">
	/// The fraction done, clamped to the range from 0 to 1, or <see langword="null"/> while the amount
	/// of work is unknown; <see cref="double.NaN"/> counts as <see langword="null"/>.
	/// </param>
	/// <param name="message">The status line to show, or <see langword="null"/> to keep the previous one.</param>
	public void Report(double? fraction, string? message = null)
	{
		lock (_tracker.Gate)
		{
			if (_state is not OperationState.Running)
				return;

			_fraction = fraction is { } value && !double.IsNaN(value) ? Math.Clamp(value, 0, 1) : null;
			_message = message ?? _message;

			_tracker.Publish(CaptureLocked());
		}

		_tracker.Drain();
	}

	/// <summary>Ends the operation as completed.</summary>
	public void Complete() => End(OperationState.Completed, message: null);

	/// <summary>Ends the operation as failed.</summary>
	/// <param name="message">Why the operation failed.</param>
	/// <exception cref="ArgumentException"><paramref name="message"/> is blank.</exception>
	public void Fail(string message)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(message);
		End(OperationState.Failed, message);
	}

	/// <summary>Ends the operation as canceled, whoever asked for the cancellation.</summary>
	public void Cancel() => End(OperationState.Canceled, message: null);

	/// <summary>
	/// Ends a still running operation as <see cref="OperationState.Failed"/>, or as <see cref="OperationState.Canceled"/>
	/// when a cancel was requested, then releases the cancellation source.
	/// </summary>
	public void Dispose()
	{
		if (Token.IsCancellationRequested)
			End(OperationState.Canceled, message: null);
		else
			End(OperationState.Failed, "The operation was disposed before it ended.");

		_cancellation?.Dispose();
	}

	/// <summary>Captures the operation; the caller holds the lock of the tracker.</summary>
	internal OperationSnapshot CaptureLocked() =>
		new(Id, Title: _title, State: _state, IsCancelable: _isCancelable, Fraction: _fraction, Message: _message);

	internal bool RequestCancel(Action<Exception> reportFault)
	{
		lock (_tracker.Gate)
		{
			if (!_isCancelable || _state is not OperationState.Running)
				return false;
		}

		return _cancellation is not null && CallbackContainment.TryCancel(_cancellation, reportFault);
	}

	private void End(OperationState state, string? message)
	{
		lock (_tracker.Gate)
		{
			if (_state is not OperationState.Running)
				return;

			_state = state;
			_message = message ?? _message;
			_fraction = state is OperationState.Completed ? 1 : _fraction;

			_tracker.Forget(Id);
			_tracker.Publish(CaptureLocked());
		}

		_tracker.Drain();
	}
}
