namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>Runs a file operation again after a short delay while it fails with a sharing or lock violation.</summary>
/// <remarks>
/// A sharing or lock violation, as a scanner or an indexer causes by holding a file briefly,
/// leaves both paths under their own names, so the operation runs again. The retry is bounded: an operation runs
/// at most once more than the number of delays it waits for, and then the failure of the last attempt propagates.
/// Any other failure propagates at once. The delays are a tuning default that a later version may change, and the token
/// is observed during each delay and not before the first attempt.
/// </remarks>
public static class SharingViolationRetry
{
	// The delays before each further attempt, so an operation runs at most once more than this array holds delays.
	private static readonly TimeSpan[] s_delays =
	[
		TimeSpan.FromMilliseconds(10),
		TimeSpan.FromMilliseconds(20),
		TimeSpan.FromMilliseconds(40),
		TimeSpan.FromMilliseconds(80),
	];

	/// <summary>
	/// Runs the operation, and runs it again after each delay while it fails with a sharing or lock violation.
	/// </summary>
	/// <param name="operation">
	/// The file operation; it leaves its paths under their own names when it fails with a sharing or lock violation.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the wait before a further attempt.</param>
	/// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled during a delay.</exception>
	public static async Task RunAsync(Action operation, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(operation);
		await RunAsync<object>(operation, checkPreconditionAsync: null, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Runs the operation, and runs it again after each delay while it fails with a sharing or lock violation,
	/// checking a precondition before each further attempt.
	/// </summary>
	/// <typeparam name="TRejection">The answer of a precondition that declines.</typeparam>
	/// <param name="operation">
	/// The file operation; it leaves its paths under their own names when it fails with a sharing or lock violation.
	/// </param>
	/// <param name="checkPreconditionAsync">
	/// Checked after each delay: returns <see langword="null"/> to let the operation run, or the answer that declines
	/// a further attempt. A <see langword="null"/> precondition checks nothing.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the wait before a further attempt.</param>
	/// <returns>
	/// <see langword="null"/> when the operation ran, or the answer of the precondition that declined
	/// a further attempt, so a path that another writer changed during the delay is reported as a conflict
	/// and not overwritten.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">
	/// The token was canceled during a delay or while the precondition ran.
	/// </exception>
	/// <remarks>
	/// The precondition does not run before the first attempt, so a caller checks the state it depends
	/// on before it calls. The token is observed after the precondition, so a cancellation that arrives while it runs
	/// ends the loop before the next attempt.
	/// </remarks>
	public static async Task<TRejection?> RunAsync<TRejection>(
		Action operation,
		Func<CancellationToken, Task<TRejection?>>? checkPreconditionAsync,
		CancellationToken cancellationToken
	)
		where TRejection : class
	{
		ArgumentNullException.ThrowIfNull(operation);

		return await RunAsync(
				operation,
				checkPreconditionAsync,
				isTransient: static exception => exception is IOException io && IsSharingViolation(io),
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	/// <summary>Runs the operation again after each delay while the predicate calls its failure transient.</summary>
	/// <param name="operation">The file operation.</param>
	/// <param name="isTransient">Tells whether a failure of the operation warrants another attempt.</param>
	/// <param name="cancellationToken">A token that can cancel the wait before a further attempt.</param>
	internal static Task RunAsync(Action operation, Func<Exception, bool> isTransient, CancellationToken cancellationToken) =>
		RunAsync<object>(operation, checkPreconditionAsync: null, isTransient, cancellationToken);

	private static async Task<TRejection?> RunAsync<TRejection>(
		Action operation,
		Func<CancellationToken, Task<TRejection?>>? checkPreconditionAsync,
		Func<Exception, bool> isTransient,
		CancellationToken cancellationToken
	)
		where TRejection : class
	{
		for (int attempt = 0; ; attempt++)
		{
			try
			{
				operation();
				return null;
			}
			catch (Exception exception) when (attempt < s_delays.Length && isTransient(exception))
			{
				// The failure is transient, so the delay below precedes another attempt.
			}

			await Task.Delay(s_delays[attempt], cancellationToken).ConfigureAwait(false);

			if (checkPreconditionAsync is not null && await checkPreconditionAsync(cancellationToken).ConfigureAwait(false) is { } rejection)
				return rejection;

			cancellationToken.ThrowIfCancellationRequested();
		}
	}

	/// <summary>
	/// Determines whether a failure is a sharing or lock violation that leaves both paths under their own names.
	/// </summary>
	/// <returns><see langword="true"/> when another process held the file and a later attempt may succeed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The set holds the sharing violation, the lock violation, and the failure
	/// of <see cref="File.Replace(string, string, string)"/> to remove the replaced file. The two failures of a replace
	/// that already moved or removed the replaced file are never retried, because the destination path is free by then.
	/// </remarks>
	public static bool IsSharingViolation(IOException exception)
	{
		ArgumentNullException.ThrowIfNull(exception);
		return exception.HResult is FileErrorCodes.SharingViolation or FileErrorCodes.LockViolation or FileErrorCodes.UnableToRemoveReplaced;
	}
}
