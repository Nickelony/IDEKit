namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>Runs a file operation again after a short delay while it fails with a sharing or lock violation.</summary>
/// <remarks>
/// <para>
/// A process that holds a file briefly, such as a scanner or an indexer, makes a replace, a move, a delete or an open fail with a sharing
/// or lock violation, which leaves both paths under their own names. The retry is bounded: an operation runs at most once more than the number
/// of delays it waits for, and then the failure of the last attempt propagates. Any other failure propagates at once.
/// </para>
/// <para>
/// The delays are a tuning default that a later version may change. The token is observed during each delay and not before the first attempt.
/// </para>
/// </remarks>
public static class SharingViolationRetry
{
	// The Windows error codes ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION and ERROR_UNABLE_TO_REMOVE_REPLACED as HRESULT values.
	private const int SharingViolationHResult = unchecked((int)0x80070020);
	private const int LockViolationHResult = unchecked((int)0x80070021);
	private const int UnableToRemoveReplacedHResult = unchecked((int)0x80070497);

	// The delays before each further attempt, so an operation runs at most once more than this array holds delays.
	private static readonly TimeSpan[] s_delays =
	[
		TimeSpan.FromMilliseconds(10),
		TimeSpan.FromMilliseconds(20),
		TimeSpan.FromMilliseconds(40),
		TimeSpan.FromMilliseconds(80),
	];

	/// <summary>Runs the operation, and runs it again after each delay while it fails with a sharing or lock violation.</summary>
	/// <param name="operation">The file operation; it leaves its paths under their own names when it fails with a sharing or lock violation.</param>
	/// <param name="cancellationToken">A token that can cancel the wait before a further attempt.</param>
	/// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled during a delay.</exception>
	public static async Task RunAsync(Action operation, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(operation);
		await RunAsync<object>(operation, precondition: null, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Runs the operation, and runs it again after each delay while it fails with a sharing or lock violation, checking a precondition
	/// before each further attempt.
	/// </summary>
	/// <typeparam name="TRejection">The answer of a precondition that declines.</typeparam>
	/// <param name="operation">The file operation; it leaves its paths under their own names when it fails with a sharing or lock violation.</param>
	/// <param name="precondition">
	/// Checks, after each delay, that the operation may still run, and returns <see langword="null"/> to let it run or the answer that declines;
	/// <see langword="null"/> checks nothing.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the wait before a further attempt.</param>
	/// <returns>
	/// <see langword="null"/> when the operation ran, or the answer of the precondition that declined a further attempt, so a path
	/// that another writer changed during the delay is reported as the conflict it is and not overwritten.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled during a delay or while the precondition ran.</exception>
	/// <remarks>
	/// The precondition does not run before the first attempt, so a caller checks the state it depends on before it calls. The token is observed
	/// after the precondition, as it is before the first attempt by a caller that checks it.
	/// </remarks>
	public static async Task<TRejection?> RunAsync<TRejection>(
		Action operation,
		Func<CancellationToken, Task<TRejection?>>? precondition,
		CancellationToken cancellationToken
	)
		where TRejection : class
	{
		ArgumentNullException.ThrowIfNull(operation);

		for (int attempt = 0; ; attempt++)
		{
			try
			{
				operation();
				return null;
			}
			catch (IOException exception) when (attempt < s_delays.Length && IsSharingViolation(exception))
			{
				// The failure left both paths under their own names, so the delay below precedes another attempt.
			}

			await Task.Delay(s_delays[attempt], cancellationToken).ConfigureAwait(false);

			if (precondition is not null && await precondition(cancellationToken).ConfigureAwait(false) is { } rejection)
				return rejection;

			cancellationToken.ThrowIfCancellationRequested();
		}
	}

	/// <summary>Determines whether a failure is a sharing or lock violation that leaves both paths under their own names.</summary>
	/// <param name="exception">The failure of a file operation.</param>
	/// <returns>
	/// <see langword="true"/> when another process held the file and a later attempt may succeed; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The set holds the sharing violation, the lock violation, and the failure of <see cref="File.Replace(string, string, string)"/> to remove
	/// the replaced file. The two failures of a replace that already moved or removed the replaced file are never retried, because the destination
	/// path is free by then.
	/// </remarks>
	public static bool IsSharingViolation(IOException exception)
	{
		ArgumentNullException.ThrowIfNull(exception);
		return exception.HResult is SharingViolationHResult or LockViolationHResult or UnableToRemoveReplacedHResult;
	}
}
