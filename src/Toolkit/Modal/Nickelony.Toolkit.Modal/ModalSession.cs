namespace Nickelony.Toolkit.Modal;

/// <summary>The answer of one modal: the content completes it, or the host that shows the modal dismisses it.</summary>
/// <typeparam name="TResult">The type of the answer.</typeparam>
/// <remarks>
/// <para>
/// A session ends once. The first call of <see cref="TryComplete"/> or <see cref="TryDismiss"/> sets
/// <see cref="Completion"/> and <see cref="Outcome"/>, raises <see cref="Ended"/> and wins over every later call, so a
/// button that is clicked twice, or a window that closes after the content answered, never answers again.
/// </para>
/// <para>
/// The host that shows the modal closes its surface when <see cref="Ended"/> is raised and calls
/// <see cref="TryDismiss"/> when the surface closes by itself. A handler of <see cref="Ended"/> runs on the thread that
/// ended the session, so a handler that touches a user interface hands the work to the thread of that interface.
/// </para>
/// </remarks>
public sealed class ModalSession<TResult>
{
	private readonly TaskCompletionSource<TResult> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TResult _dismissedResult;

	private int _outcome = (int)ModalOutcome.Unknown;

	/// <summary>Creates a session that has not ended.</summary>
	/// <param name="dismissedResult">
	/// The result of a modal that closes before its content answers, such as the outcome of the cancel button of a
	/// dialog, or <see langword="default"/> when it has none.
	/// </param>
	public ModalSession(TResult dismissedResult) => _dismissedResult = dismissedResult;

	/// <summary>
	/// Raised once, on the thread that ended the session, after <see cref="Completion"/> is set; a host closes the surface of
	/// the modal in response.
	/// </summary>
	public event EventHandler? Ended;

	/// <summary>The answer, which completes when the session ends.</summary>
	public Task<TResult> Completion => _completion.Task;

	/// <summary>Whether the session has ended.</summary>
	public bool IsEnded => Outcome != ModalOutcome.Unknown;

	/// <summary>How the session ended, or <see cref="ModalOutcome.Unknown"/> while it has not.</summary>
	public ModalOutcome Outcome => (ModalOutcome)Volatile.Read(ref _outcome);

	/// <summary>Ends the session with the answer of the content.</summary>
	/// <param name="result">The answer.</param>
	/// <returns><see langword="false"/> when the session had already ended, so <paramref name="result"/> is dropped.</returns>
	/// <exception cref="AggregateException">One or more handlers of <see cref="Ended"/> threw.</exception>
	/// <remarks>
	/// Every handler of <see cref="Ended"/> runs, and the session has ended, before the exception reaches the caller.
	/// </remarks>
	public bool TryComplete(TResult result) => End(ModalOutcome.Completed, result);

	/// <summary>Ends the session with the dismissed result, which a host calls when the modal closes by itself.</summary>
	/// <returns><see langword="false"/> when the session had already ended.</returns>
	/// <inheritdoc cref="TryComplete" path="/exception|/remarks"/>
	public bool TryDismiss() => End(ModalOutcome.Dismissed, _dismissedResult);

	private bool End(ModalOutcome outcome, TResult result)
	{
		if (Interlocked.CompareExchange(ref _outcome, (int)outcome, (int)ModalOutcome.Unknown) != (int)ModalOutcome.Unknown)
			return false;

		_ = _completion.TrySetResult(result);

		RaiseEnded();

		return true;
	}

	// A handler that throws must not keep the handlers after it from closing their surfaces, so each runs and the faults reach the caller together.
	private void RaiseEnded()
	{
		List<Exception>? faults = null;

		foreach (Delegate handler in Ended?.GetInvocationList() ?? [])
		{
			try
			{
				((EventHandler)handler)(this, EventArgs.Empty);
			}
			catch (Exception exception)
			{
				(faults ??= []).Add(exception);
			}
		}

		if (faults is not null)
			throw new AggregateException(faults);
	}
}
