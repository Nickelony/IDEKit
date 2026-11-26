namespace Nickelony.Toolkit.Modal;

/// <summary>The answer of one modal: the content completes it, or the host that shows the modal dismisses it.</summary>
/// <typeparam name="TResult">The type of the answer.</typeparam>
/// <remarks>
/// <para>
/// A session ends once. The first call of <see cref="TryComplete"/> or <see cref="TryDismiss"/> sets
/// <see cref="Result"/> and <see cref="Outcome"/>, raises <see cref="Ended"/> and wins over every later call, so a
/// button that is clicked twice, or a window that closes after the content answered, never answers again.
/// </para>
/// <para>
/// The host that shows the modal closes its surface when <see cref="Ended"/> is raised and calls
/// <see cref="TryDismiss"/> when the surface closes by itself.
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
	/// Raised once, on the thread that ended the session, after <see cref="Result"/> is set; a host closes the surface of
	/// the modal in response.
	/// </summary>
	public event EventHandler? Ended;

	/// <summary>The answer, which completes when the session ends.</summary>
	public Task<TResult> Result => _completion.Task;

	/// <summary>Whether the session has ended.</summary>
	public bool IsEnded => Outcome != ModalOutcome.Unknown;

	/// <summary>How the session ended, or <see cref="ModalOutcome.Unknown"/> while it has not.</summary>
	public ModalOutcome Outcome => (ModalOutcome)Volatile.Read(ref _outcome);

	/// <summary>Ends the session with the answer of the content.</summary>
	/// <param name="result">The answer.</param>
	/// <returns><see langword="false"/> when the session had already ended, so <paramref name="result"/> is dropped.</returns>
	public bool TryComplete(TResult result) => End(ModalOutcome.Completed, result);

	/// <summary>Ends the session with the dismissed result, which a host calls when the modal closes by itself.</summary>
	/// <returns><see langword="false"/> when the session had already ended.</returns>
	public bool TryDismiss() => End(ModalOutcome.Dismissed, _dismissedResult);

	private bool End(ModalOutcome outcome, TResult result)
	{
		if (Interlocked.CompareExchange(ref _outcome, (int)outcome, (int)ModalOutcome.Unknown) != (int)ModalOutcome.Unknown)
			return false;

		_ = _completion.TrySetResult(result);

		Ended?.Invoke(this, EventArgs.Empty);

		return true;
	}
}
