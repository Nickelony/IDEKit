namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>
/// Replaces a folder with a staged folder so that a failed replacement leaves the old folder working.
/// </summary>
/// <remarks>
/// <para>
/// A component folder that an update deletes and extracts in place is empty or half written when the update fails.
/// The replacer swaps instead: the caller stages the complete new folder beside the destination, and the replacer moves
/// the old folder aside, moves the staged folder in, and deletes the old folder. A move within a volume is a rename,
/// so the destination holds the old folder or the new one and never a mix.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// When the staged folder cannot be moved in, the replacer puts the old folder back and ends
/// as <see cref="AtomicFolderReplaceOutcome.RolledBack"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A move that fails with a sharing violation or an access refusal runs again after a short delay,
/// a bounded number of times, because a scanner or an indexer holds a folder briefly. A process that works
/// in the folder, or holds a file of it open, keeps the move failing, and <see cref="FileHolderLocator"/> names it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The token is observed before the old folder is moved and during the delays before that move.
/// Once the old folder is aside, the replacer runs to its end, because a swap that stopped there would leave
/// the destination missing.
/// </description>
/// </item>
/// <item>
/// <description>
/// Every await of <see cref="ReplaceAsync"/> resumes without the context of the caller (<c>ConfigureAwait(false)</c>),
/// and the delays of the retries are bounded, so a synchronous caller may block on the task without a deadlock.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class AtomicFolderReplacer
{
	private readonly FolderPrimitives _primitives;

	/// <summary>Creates a replacer that acts on the local file system.</summary>
	public AtomicFolderReplacer()
		: this(FolderPrimitives.Default) { }

	internal AtomicFolderReplacer(FolderPrimitives primitives) => _primitives = primitives;

	/// <summary>
	/// Names a folder beside the destination where the caller stages the new content, so the swap never crosses
	/// a volume.
	/// </summary>
	/// <param name="destinationFolderPath">The folder to be replaced.</param>
	/// <returns>
	/// A sibling of the destination that no folder holds, named with a leading dot, so Linux and macOS hide
	/// it and Windows shows it; the replacer creates nothing.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="destinationFolderPath"/> is blank or names a volume root.
	/// </exception>
	public static string GetStagedFolderPath(string destinationFolderPath) => SiblingPath(destinationFolderPath, "staged");

	/// <summary>Replaces the destination folder with the staged folder.</summary>
	/// <param name="request">The staged folder, the destination and the backup.</param>
	/// <param name="cancellationToken">A token that can cancel the replacement before the old folder is moved.</param>
	/// <returns>The outcome; an I/O or authorization error is reported through it and not thrown.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The request cannot be carried out:
	/// <list type="bullet">
	/// <item><description>A path of the request is blank.</description></item>
	/// <item><description>The staged folder and the destination are the same folder.</description></item>
	/// <item>
	/// <description>
	/// The destination is a volume root and <see cref="AtomicFolderReplaceRequest.BackupFolderPath"/> is
	/// <see langword="null"/>.
	/// </description>
	/// </item>
	/// </list>
	/// </exception>
	public async Task<AtomicFolderReplaceResult> ReplaceAsync(AtomicFolderReplaceRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		string staged = Path.GetFullPath(request.StagedFolderPath);
		string destination = Path.GetFullPath(request.DestinationFolderPath);
		string backup = request.BackupFolderPath is { } named ? Path.GetFullPath(named) : SiblingPath(destination, "old");

		if (string.Equals(staged, destination, _primitives.PathComparison))
			throw new ArgumentException("The staged folder and the destination are the same folder.", nameof(request));

		if (cancellationToken.IsCancellationRequested)
			return new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.Canceled);

		if (!_primitives.DirectoryExists(staged))
		{
			return new AtomicFolderReplaceResult(
				AtomicFolderReplaceOutcome.Failed,
				new DirectoryNotFoundException($"The staged folder '{staged}' does not exist.")
			);
		}

		try
		{
			if (!_primitives.DirectoryExists(destination))
			{
				await MoveAsync(staged, destination, cancellationToken).ConfigureAwait(false);
				return new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.Replaced);
			}

			await MoveAsync(destination, backup, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.Canceled);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.Failed, exception);
		}

		return await FinishAsync(staged, destination, backup, keepBackup: request.KeepBackup).ConfigureAwait(false);
	}

	// The old folder is aside, so the swap runs to its end whatever the token says.
	private async Task<AtomicFolderReplaceResult> FinishAsync(string staged, string destination, string backup, bool keepBackup)
	{
		try
		{
			await MoveAsync(staged, destination, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return await RollBackAsync(destination, backup, exception).ConfigureAwait(false);
		}

		if (keepBackup)
			return new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.Replaced, BackupFolderPath: backup);

		try
		{
			_primitives.DeleteDirectory(backup);
			return new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.Replaced);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The destination holds the new content, so the swap succeeded and the old content that could not be deleted is reported for the caller to remove.
			return new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.Replaced, exception, backup);
		}
	}

	private async Task<AtomicFolderReplaceResult> RollBackAsync(string destination, string backup, Exception cause)
	{
		try
		{
			await MoveAsync(backup, destination, CancellationToken.None).ConfigureAwait(false);
			return new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.RolledBack, cause);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new AtomicFolderReplaceResult(AtomicFolderReplaceOutcome.RollbackFailed, new AggregateException(cause, exception), backup);
		}
	}

	private Task MoveAsync(string source, string destination, CancellationToken cancellationToken)
	{
		return SharingViolationRetry.RunAsync(
			() => _primitives.MoveDirectory(source, destination),

			isTransient: static exception =>
				exception is UnauthorizedAccessException || (exception is IOException io && SharingViolationRetry.IsSharingViolation(io)),

			cancellationToken
		);
	}

	private static string SiblingPath(string folderPath, string kind)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

		string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folderPath));

		string parent =
			Path.GetDirectoryName(full)
			?? throw new ArgumentException($"'{folderPath}' names a volume root, which has no sibling.", nameof(folderPath));

		return Path.Combine(parent, $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.{kind}");
	}
}
