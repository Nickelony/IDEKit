namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>Runs a publish or a cleanup again after a short delay while it fails with a sharing or lock violation.</summary>
/// <remarks>
/// A sharing or lock violation leaves both paths under their own names, which a process that held the file briefly, such as a scanner
/// or an indexer, causes. The retry is bounded, so an operation runs at most once more than the delays it waits for.
/// </remarks>
internal static class TransientFailureRetry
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

	// Runs the operation, and runs it again after each delay while it fails with a sharing or lock violation. The precondition runs before
	// each retry, so a destination that another writer changed during the delay ends the write instead of being overwritten, and the token is
	// observed after it, as before the first attempt. Returns false when the precondition declined a retry, and true when the operation ran;
	// the failure of the last attempt propagates.
	internal static async Task<bool> RunAsync(
		Action operation,
		Func<CancellationToken, Task<bool>>? precondition,
		CancellationToken cancellationToken
	)
	{
		for (int attempt = 0; ; attempt++)
		{
			try
			{
				operation();
				return true;
			}
			catch (IOException exception) when (attempt < s_delays.Length && IsSharingFailure(exception))
			{
				// The failure left both paths under their own names, so the delay below precedes another attempt.
			}

			await Task.Delay(s_delays[attempt], cancellationToken).ConfigureAwait(false);

			if (precondition is not null && !await precondition(cancellationToken).ConfigureAwait(false))
				return false;

			cancellationToken.ThrowIfCancellationRequested();
		}
	}

	// A sharing violation, a lock violation, or a File.Replace that could not remove the replaced file leaves both files under their own
	// names. ERROR_UNABLE_TO_MOVE_REPLACEMENT and ERROR_UNABLE_TO_MOVE_REPLACEMENT_2 mean that File.Replace already moved or removed the
	// replaced file, so they are never retried.
	internal static bool IsSharingFailure(IOException exception) =>
		exception.HResult is SharingViolationHResult or LockViolationHResult or UnableToRemoveReplacedHResult;
}
