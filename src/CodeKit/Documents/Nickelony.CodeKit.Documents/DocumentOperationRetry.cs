namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Repeats a store call that the store refused with its <c>OperationInProgress</c> outcome, so a host waits a bounded time
/// for the operation that holds a document.
/// </summary>
/// <remarks>
/// <para>
/// A gated operation of the store (a save, a rename, a close, a reload) refuses at once while another operation holds
/// the document, and that stays the default. A host that meets the refusal in the ordinary course, such as a save that a
/// file watcher's reload races, wraps the call here instead of writing its own loop. The wait is bounded: the call runs at
/// most <c>attempts</c> times, and the result of the last attempt is returned whether or not it is still refused.
/// </para>
/// <para>
/// The helper reads no outcome itself, because each operation has an outcome enum of its own: the host names the refusal
/// in <c>isInProgress</c>, as <c>result => result.Outcome == DocumentSaveOutcome.OperationInProgress</c> does for a save.
/// </para>
/// </remarks>
public static class DocumentOperationRetry
{
	private const int DefaultAttempts = 20;

	private static readonly TimeSpan s_defaultDelay = TimeSpan.FromMilliseconds(50);

	/// <summary>
	/// Runs the call, and runs it again after a delay while its result says that an operation held the document.
	/// </summary>
	/// <typeparam name="TResult">The result type of the store call.</typeparam>
	/// <param name="operation">The store call, which receives the token to pass on to the store.</param>
	/// <param name="isInProgress">Whether a result is the refusal because an operation held the document.</param>
	/// <param name="attempts">The most times that the call runs, which is at least one; 20 by default.</param>
	/// <param name="delay">The wait between two attempts; 50 milliseconds by default.</param>
	/// <param name="cancellationToken">A token that is passed to the call and that cancels the wait between attempts.</param>
	/// <returns>The result of the first attempt that is not refused, or the result of the last attempt.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="operation"/> or <paramref name="isInProgress"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="attempts"/> is less than one, or <paramref name="delay"/> is negative.
	/// </exception>
	/// <exception cref="OperationCanceledException">The token was canceled during a delay.</exception>
	/// <remarks>
	/// An exception of the call propagates at once and is not repeated. Only a refused result is repeated, so a save
	/// whose attempt wrote the file is never run a second time.
	/// </remarks>
	public static async Task<TResult> WhileInProgressAsync<TResult>(
		Func<CancellationToken, Task<TResult>> operation,
		Func<TResult, bool> isInProgress,
		int attempts = DefaultAttempts,
		TimeSpan? delay = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(operation);
		ArgumentNullException.ThrowIfNull(isInProgress);
		ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);

		TimeSpan wait = delay ?? s_defaultDelay;

		ArgumentOutOfRangeException.ThrowIfLessThan(wait, TimeSpan.Zero, nameof(delay));

		TResult result = await operation(cancellationToken).ConfigureAwait(false);

		for (int attempt = 1; attempt < attempts && isInProgress(result); attempt++)
		{
			await Task.Delay(wait, cancellationToken).ConfigureAwait(false);

			result = await operation(cancellationToken).ConfigureAwait(false);
		}

		return result;
	}
}
