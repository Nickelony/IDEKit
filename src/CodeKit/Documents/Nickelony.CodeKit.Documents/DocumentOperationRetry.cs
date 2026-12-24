namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Repeats a store call that the store refused with its <c>OperationInProgress</c> outcome, so a host waits a bounded
/// time for the operation that holds a document.
/// </summary>
/// <remarks>
/// <para>
/// A gated operation of the store (a save, a rename, a close, a reload) refuses at once while another operation holds
/// the document, and that stays the default. A host that meets the refusal in the ordinary course, such as a save that
/// a file watcher's reload races, wraps the call here instead of writing its own loop. The wait is bounded: the call
/// runs at most <c>attempts</c> times, and the result of the last attempt is returned whether or not it is still
/// refused.
/// </para>
/// <para>
/// A check that the host made before the call can be untrue after the wait, because the operation that held the document
/// can have brought newer text. So a call that loses text, such as a save over a file, a replacement or a delete, names
/// the version and the stamp of the moment that it was asked for, and the store refuses it when they are out of date. A
/// host does not read the latest version for the next attempt: it would agree to lose a text that nobody saw. What the
/// store does not know, such as whether a file is empty or a file that it does not track, the call checks again in each
/// attempt. A save of the host that ran in front of another one is no newer text: when the version is still the same, the
/// next attempt expects the stamp that the store tracks for it. Only a call that loses no text reads the latest version, as a rename that takes the newer text along and a
/// close of a document without unsaved changes do.
/// </para>
/// <para>
/// The helper reads no outcome itself, because each operation has an outcome enum of its own: the host names the
/// refusal in <c>isInProgress</c>, as <c>result => result.Outcome == DocumentSaveOutcome.OperationInProgress</c> does
/// for a save.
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
	/// <param name="operation">
	/// The store call, which receives the token to pass on to the store. The first call runs on the thread that called
	/// this method, and a repeated call on a thread-pool thread.
	/// </param>
	/// <param name="isInProgress">Whether a result is the refusal because an operation held the document.</param>
	/// <param name="attempts">The most times that the call runs, which is at least one; 20 by default.</param>
	/// <param name="delay">The wait between two attempts, at most about 24 days; 50 milliseconds by default.</param>
	/// <param name="cancellationToken">
	/// A token that is passed to the call and that ends the wait between attempts; a cancel during the wait ends with
	/// the answer of the call to the canceled token, which is its own <c>Canceled</c> result.
	/// </param>
	/// <returns>The result of the first attempt that is not refused, or the result of the last attempt.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="operation"/> or <paramref name="isInProgress"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="attempts"/> is less than one, or <paramref name="delay"/> is negative or longer than about 24
	/// days.
	/// </exception>
	/// <remarks>
	/// An exception of the call propagates at once and is not repeated. The helper throws nothing for a canceled token:
	/// it calls the operation once more, so a store call reports <c>Canceled</c> as it does when it is called bare, and
	/// an operation of the host that throws for a canceled token still throws. Only a refused result is repeated, so a
	/// save whose attempt wrote the file is never run a second time.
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
		ArgumentOutOfRangeException.ThrowIfGreaterThan(wait, TimeSpan.FromMilliseconds(int.MaxValue), nameof(delay));

		TResult result = await operation(cancellationToken).ConfigureAwait(false);

		for (int attempt = 1; attempt < attempts && isInProgress(result); attempt++)
		{
			try
			{
				await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				// The wait ended by cancellation, so one more call hands the canceled token to the operation, which answers it.
				return await operation(cancellationToken).ConfigureAwait(false);
			}

			result = await operation(cancellationToken).ConfigureAwait(false);
		}

		return result;
	}
}
