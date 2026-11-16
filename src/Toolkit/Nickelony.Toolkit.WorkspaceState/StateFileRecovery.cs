using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>
/// Names the recovery copy of a state file and keeps the new content there when the staged file could not be moved
/// onto the file.
/// </summary>
/// <remarks>
/// A publish that replaces a state file can remove the old file and then fail to move the staged
/// file onto the freed name. The store then keeps the staged file, the only copy of the new content, beside the state
/// file under the recovery name, which every read honors. The name is the file name plus a fixed suffix,
/// because every process and every version that opens the folder must agree on it without a shared configuration,
/// and a temporary name would be invisible to them. A host cannot name a state file with the suffix.
/// </remarks>
internal sealed class StateFileRecovery(AtomicFilePrimitives primitives)
{
	/// <summary>The suffix that the recovery file of a state file carries.</summary>
	internal const string Suffix = ".recovered";

	// The waits between the attempts to move a kept staged file onto the state file. The writer's own retry of a sharing violation precedes
	// each attempt, so the waits cover a holder that outlasts it.
	private static readonly TimeSpan[] s_recoveryDelays = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300)];

	/// <summary>Returns the path of the recovery file of a state file.</summary>
	/// <param name="filePath">The normalized path of the state file.</param>
	internal static string PathOf(string filePath) => filePath + Suffix;

	/// <summary>
	/// Determines whether a file name is the name of a recovery file, which a host cannot use for a state file.
	/// </summary>
	/// <param name="fileName">The name of a file in the state folder.</param>
	internal static bool IsRecoveryName(string fileName) => fileName.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase);

	// The replace removed the state file and the staged file holds the only copy of the new content. The staged file is moved onto the state file
	// in a few attempts that do not observe the caller's token, because a cancellation here would leave the file missing. When that fails
	// the staged file is moved to the recovery name, which every read honors, and the result stays unknown. A file that another writer put at the
	// path meanwhile is complete, so the staged file is removed and the write is rejected.
	internal async Task<AtomicWriteResult> RecoverAsync(string filePath, string stagedPath, Exception? publishException)
	{
		Exception? moveException = null;

		for (int attempt = 0; attempt <= s_recoveryDelays.Length; attempt++)
		{
			if (attempt > 0)
				await Task.Delay(s_recoveryDelays[attempt - 1], CancellationToken.None).ConfigureAwait(false);

			if (primitives.FileExists(filePath))
			{
				await DeleteBestEffortAsync(stagedPath).ConfigureAwait(false);
				return new AtomicWriteResult(AtomicWriteOutcome.Rejected);
			}

			try
			{
				await SharingViolationRetry.RunAsync(() => primitives.MoveFile(stagedPath, filePath), CancellationToken.None).ConfigureAwait(false);
				RemoveRecoveryFile(filePath);

				return new AtomicWriteResult(AtomicWriteOutcome.Written);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				moveException = exception;
			}
		}

		string recoveryPath = PathOf(filePath);
		string backupPath = stagedPath + ".bak";

		List<Exception> causes = [.. new[] { publishException, moveException }.OfType<Exception>()];

		try
		{
			// A recovery file that is a link would send the kept content wherever the link points, as a state file that is a link would.
			if (new FileInfo(recoveryPath).LinkTarget is not null)
				throw new IOException($"The recovery file '{recoveryPath}' is a link, so nothing is written through it.");

			await SharingViolationRetry
				.RunAsync(
					() =>
					{
						if (primitives.FileExists(recoveryPath))
							primitives.ReplaceFile(stagedPath, recoveryPath, backupPath);
						else
							primitives.MoveFile(stagedPath, recoveryPath);
					},

					CancellationToken.None
				)
				.ConfigureAwait(false);

			await DeleteBestEffortAsync(backupPath).ConfigureAwait(false);

			return new AtomicWriteResult(
				AtomicWriteOutcome.PublishStateUnknown,

				new IOException(
					$"The replace removed '{filePath}' and the new content could not be moved onto it. The content is kept in '{recoveryPath}', which reads use while '{filePath}' is missing.",
					new AggregateException(causes)
				)
			);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			causes.Add(exception);

			await RestoreBackupAsync(backupPath, recoveryPath).ConfigureAwait(false);

			return new AtomicWriteResult(
				AtomicWriteOutcome.PublishStateUnknown,

				new IOException(
					$"The replace removed '{filePath}' and the new content could not be moved onto it or to '{recoveryPath}'. The content is kept in '{stagedPath}'.",
					new AggregateException(causes)
				)
			);
		}
	}

	// The state file was published, so a recovery file beside it holds older content and must not come back if the file is deleted later.
	internal void RemoveRecoveryFile(string filePath)
	{
		try
		{
			primitives.DeleteFile(PathOf(filePath));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A recovery file that stays is harmless while the state file exists, and the next publish removes it again.
		}
	}

	// A replace of the recovery file that failed after it set the old recovery file aside leaves that file at the backup path. It goes back while
	// the recovery name is free, and it stays at the backup path when it cannot, because it may be the only copy of the older content.
	private async Task RestoreBackupAsync(string backupPath, string recoveryPath)
	{
		try
		{
			if (!primitives.FileExists(backupPath))
				return;

			if (primitives.FileExists(recoveryPath))
			{
				await DeleteBestEffortAsync(backupPath).ConfigureAwait(false);
			}
			else
			{
				await SharingViolationRetry
					.RunAsync(() => primitives.MoveFile(backupPath, recoveryPath), CancellationToken.None)
					.ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The old recovery file stays at the backup path, and the result already tells the caller where the new content is.
		}
	}

	private async Task DeleteBestEffortAsync(string path)
	{
		try
		{
			await SharingViolationRetry.RunAsync(() => primitives.DeleteFile(path), CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The file is a leftover that only costs space, and the result already tells the caller what happened to its write.
		}
	}
}
