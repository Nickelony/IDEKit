using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;

namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>
/// Replaces a local file through a staged temporary file, so a reader never sees a partial file and a failed write
/// keeps the original.
/// </summary>
/// <remarks>
/// <para>
/// The bytes are staged beside the destination and flushed to the physical device before the destination is touched,
/// so after a crash or a power loss the destination holds either the old content or the complete new content.
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/AtomicFilesGuide.md">atomic files guide</see>
/// states the platform differences and the exceptions to the guarantee.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The staged file is removed on every path, except when it holds the only copy of the new content or a process keeps
/// it open past the cleanup's retries.
/// </description>
/// </item>
/// <item>
/// <description>
/// On Windows, a replace can make the destination name absent for a moment, and the staged file takes the access
/// control list of the old file, so no entry that the old list lacks reaches the new content.
/// </description>
/// </item>
/// <item>
/// <description>
/// On a Unix-like system, the staged file takes the permission bits of the old file, so the new content
/// is never readable by more users than the old content was.
/// </description>
/// </item>
/// <item><description>The destination's folder must exist, and the writer does not create it.</description></item>
/// <item>
/// <description>
/// A destination that is a symbolic link is written through to the file it points at, and the link stays.
/// </description>
/// </item>
/// <item>
/// <description>
/// Nothing coordinates two writers of one destination: the last publish wins,
/// and an <see cref="AtomicWriteOptions.CheckPreconditionAsync"/> detects a change that happened before the publish.
/// </description>
/// </item>
/// <item>
/// <description>
/// Every await of <see cref="WriteAsync"/> and <see cref="WriteStreamAsync"/> resumes without the context of the caller
/// (<c>ConfigureAwait(false)</c>), and the delays of the retries are bounded, so a synchronous caller may block
/// on the task without a deadlock, as long as a callback that it passes does not wait for the blocked thread,
/// such as by an await that resumes on the context of the caller.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class AtomicFileWriter
{
	// The answer of a precondition that declined, as the retry reports it.
	private static readonly object s_declined = new();

	// The owner, group and other bits of a mode, without the set-user-ID, set-group-ID and sticky bits.
	private const UnixFileMode PermissionBits =
		UnixFileMode.UserRead
		| UnixFileMode.UserWrite
		| UnixFileMode.UserExecute
		| UnixFileMode.GroupRead
		| UnixFileMode.GroupWrite
		| UnixFileMode.GroupExecute
		| UnixFileMode.OtherRead
		| UnixFileMode.OtherWrite
		| UnixFileMode.OtherExecute;

	private readonly AtomicFilePrimitives _primitives;

	/// <summary>Creates a writer that acts on the local file system.</summary>
	public AtomicFileWriter()
		: this(AtomicFilePrimitives.Default) { }

	/// <summary>Creates a writer that publishes and cleans up through the given operations.</summary>
	/// <param name="primitives">The operations to publish and clean up with.</param>
	/// <exception cref="ArgumentNullException"><paramref name="primitives"/> is <see langword="null"/>.</exception>
	public AtomicFileWriter(AtomicFilePrimitives primitives)
	{
		ArgumentNullException.ThrowIfNull(primitives);
		_primitives = primitives;
	}

	/// <summary>Writes the content to the destination so that the destination is never left partial.</summary>
	/// <param name="destinationPath">The path of the file to write.</param>
	/// <param name="content">The complete new content of the file.</param>
	/// <param name="options">
	/// What to expect at the destination, or <see langword="null"/> for <see cref="AtomicWriteOptions.Default"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>
	/// The outcome of the write; an I/O or authorization error is reported through it and not thrown.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="destinationPath"/> is blank.</exception>
	/// <exception cref="OperationCanceledException">
	/// The precondition throws one while <paramref name="cancellationToken"/> is not canceled.
	/// </exception>
	/// <remarks>
	/// A token that is canceled before the publish starts ends the write as <see cref="AtomicWriteOutcome.Canceled"/>
	/// and leaves the destination as it was. The publish itself is not interrupted, so a token canceled
	/// after it started does not undo it. A cancellation that the caller's token does not account for propagates,
	/// and the staged file is removed.
	/// </remarks>
	public Task<AtomicWriteResult> WriteAsync(
		string destinationPath,
		ReadOnlyMemory<byte> content,
		AtomicWriteOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		return WriteStreamAsync(
			destinationPath,
			writeContentAsync: (stream, token) => stream.WriteAsync(content, token).AsTask(),
			options,
			cancellationToken
		);
	}

	/// <summary>
	/// Writes the content that a callback streams to the destination so that the destination is never left partial.
	/// </summary>
	/// <param name="destinationPath">The path of the file to write.</param>
	/// <param name="writeContentAsync">
	/// Writes the complete new content to the staged stream, which is positioned at the start and writable. It starts
	/// on the thread that calls this method and may continue on a pool thread, so it touches no object that a thread
	/// owns without marshaling to that thread.
	/// </param>
	/// <param name="options">
	/// What to expect at the destination, or <see langword="null"/> for <see cref="AtomicWriteOptions.Default"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>
	/// The outcome of the write; an I/O or authorization error is reported through it and not thrown.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="destinationPath"/> is blank.</exception>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="writeContentAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// The precondition or <paramref name="writeContentAsync"/> throws one while <paramref name="cancellationToken"/> is not canceled.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The writer owns the staged stream: it flushes it to the physical device and disposes it after the callback returns,
	/// so the callback neither flushes nor disposes it. The stream is a seekable <see cref="FileStream"/> that the
	/// callback may also read back, and the callback may stream a source of any size without holding it in memory.
	/// </para>
	/// <para>
	/// An <see cref="IOException"/> or an <see cref="UnauthorizedAccessException"/> that the callback throws, such as a failed
	/// read of its source, ends the write as <see cref="AtomicWriteOutcome.Failed"/> with the destination untouched.
	/// A cancellation that <paramref name="cancellationToken"/> accounts for ends it as
	/// <see cref="AtomicWriteOutcome.Canceled"/>, and any other exception propagates after the staged file is removed.
	/// The remarks of <see cref="WriteAsync"/> state the guarantees that hold for both methods.
	/// </para>
	/// </remarks>
	public async Task<AtomicWriteResult> WriteStreamAsync(
		string destinationPath,
		Func<Stream, CancellationToken, Task> writeContentAsync,
		AtomicWriteOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
		ArgumentNullException.ThrowIfNull(writeContentAsync);

		options ??= AtomicWriteOptions.Default;

		// A symbolic link at the destination keeps its place: the writer stages beside the file the link finally points at and publishes onto
		// that file. A link whose target is absent is written through and creates the target, and a link loop ends the write as Failed.
		string publishPath;

		try
		{
			publishPath = SymbolicLinkResolver.Resolve(destinationPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new AtomicWriteResult(AtomicWriteOutcome.Failed, exception);
		}

		// The staged file is created next to the destination so the publish step never crosses volumes, which File.Replace and File.Move
		// do not support. A destination that is itself a volume root has no parent folder; the root is its own folder.
		string directory =
			Path.GetDirectoryName(publishPath)
			?? Path.GetPathRoot(publishPath)
			?? throw new ArgumentException($"The destination path '{destinationPath}' has no directory.", nameof(destinationPath));

		string name = Guid.NewGuid().ToString("N");
		string stagedPath = Path.Combine(directory, $".{name}.tmp");

		// Where a replace leaves the old file while it runs, beside the staged file so the replace never crosses a volume.
		string backupPath = Path.Combine(directory, $".{name}.bak");

		// Set once the publish started, so an error after that point is reported as a publish whose state is unknown and not as a write that
		// published nothing.
		bool publishStarted = false;

		// Set when the staged file holds the only copy of the new content, so the cleanup keeps it.
		bool keepsStagedFile = false;

		// Set when the old file could not be put back and its only copy is the file at the backup path, so the cleanup keeps it.
		bool keepsBackupFile = false;

		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (CheckDestinationKind(publishPath, options.Mode) is { } unexpected)
				return new AtomicWriteResult(AtomicWriteOutcome.Failed, unexpected);

			// The staged file takes the destination's mode when it is created, so the new content is never readable by more users than the old
			// content was, even for the time between the staging and the publish.
			UnixFileMode? destinationMode = CaptureUnixFileMode(publishPath, destinationExists: options.Mode != AtomicWriteMode.CreateNew);

			// On Windows the staged file takes the access control list of the destination in the same way, from its first byte on.
			FileSecurity? destinationSecurity = CaptureWindowsAccessControl(
				publishPath,
				destinationExists: options.Mode != AtomicWriteMode.CreateNew
			);

			DateTime stagedTimeUtc = await StageAsync(
					stagedPath,
					writeContentAsync,
					lastWriteTimeUtc: options.LastWriteTimeUtc,
					destinationMode,
					destinationSecurity,
					cancellationToken
				)
				.ConfigureAwait(false);

			cancellationToken.ThrowIfCancellationRequested();

			if (options.CheckPreconditionAsync is { } checkPreconditionAsync && !await checkPreconditionAsync(cancellationToken).ConfigureAwait(false))
				return new AtomicWriteResult(AtomicWriteOutcome.Rejected);

			cancellationToken.ThrowIfCancellationRequested();

			publishStarted = true;

			// The publish reports false when the precondition declined a retry, and then nothing was published.
			return await PublishAsync(stagedPath, backupPath, destinationPath: publishPath, options, cancellationToken).ConfigureAwait(false)
				? new AtomicWriteResult(AtomicWriteOutcome.Written) { LastWriteTimeUtc = stagedTimeUtc }
				: new AtomicWriteResult(AtomicWriteOutcome.Rejected);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return new AtomicWriteResult(AtomicWriteOutcome.Canceled);
		}
		catch (PreconditionException wrapped)
		{
			return new AtomicWriteResult(AtomicWriteOutcome.Failed, wrapped.InnerException);
		}
		catch (UnauthorizedAccessException exception)
		{
			return new AtomicWriteResult(AtomicWriteOutcome.Failed, exception);
		}
		catch (IOException exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			// A replace that finds no destination, or a staging or move into a missing folder, changed nothing.
			return new AtomicWriteResult(AtomicWriteOutcome.Failed, exception);
		}
		catch (IOException exception) when (SharingViolationRetry.IsSharingViolation(exception))
		{
			// Every attempt met a sharing or lock violation, which leaves both files under their own names, so nothing was published.
			return new AtomicWriteResult(AtomicWriteOutcome.Failed, exception);
		}
		catch (DestinationExistsException exception)
		{
			// A move onto a destination that another writer created meanwhile published nothing and left that writer's file intact.
			return new AtomicWriteResult(AtomicWriteOutcome.Failed, exception.InnerException);
		}
		catch (IOException exception) when (publishStarted && LeftTheReplacementUnmoved(exception, publishPath, stagedPath))
		{
			(AtomicWriteResult result, keepsStagedFile, keepsBackupFile) = await PublishUnmovedReplacementAsync(
					stagedPath,
					backupPath,
					destinationPath: publishPath,
					replaceException: exception
				)
				.ConfigureAwait(false);

			return result;
		}
		catch (IOException exception)
		{
			return new AtomicWriteResult(publishStarted ? AtomicWriteOutcome.PublishStateUnknown : AtomicWriteOutcome.Failed, exception);
		}
		catch (PlatformNotSupportedException exception)
		{
			return new AtomicWriteResult(publishStarted ? AtomicWriteOutcome.PublishStateUnknown : AtomicWriteOutcome.Failed, exception);
		}
		finally
		{
			if (!keepsStagedFile)
				await DeleteBestEffortAsync(stagedPath).ConfigureAwait(false);

			// Only a replace sets a file aside; a move onto an absent destination has nothing to remove.
			if (!keepsBackupFile && options.Mode != AtomicWriteMode.CreateNew)
				await DeleteBestEffortAsync(backupPath).ConfigureAwait(false);
		}
	}

	// Publishes the staged file by a replace or a move and returns false when the precondition declined. A mode that names the state of
	// the destination uses the matching operation.
	//
	// ReplaceOrCreate picks the operation from one existence probe. A destination created or deleted since then fails the pick in the way
	// the other operation cures, so the pick is made once more. That failure shows a change at the destination, so the precondition runs
	// again before the second pick, as it does before a retry.
	private async Task<bool> PublishAsync(
		string stagedPath,
		string backupPath,
		string destinationPath,
		AtomicWriteOptions options,
		CancellationToken cancellationToken
	)
	{
		Func<CancellationToken, Task<object?>>? checkPreconditionAsync = AsDeclination(options.CheckPreconditionAsync);

		for (int attempt = 0; ; attempt++)
		{
			bool replacesExisting = options.Mode switch
			{
				AtomicWriteMode.ReplaceExisting => true,
				AtomicWriteMode.CreateNew => false,
				_ => _primitives.FileExists(destinationPath),
			};

			// The staged file took the destination's mode when it was created, but the umask can narrow a created file and the special bits are
			// not part of the creation mode, so the mode is captured again here and re-applied after the publish on Unix-like systems.
			UnixFileMode? preservedMode = CaptureUnixFileMode(destinationPath, replacesExisting);

			Action publish = replacesExisting
				? () => _primitives.ReplaceFile(stagedPath, destinationPath, backupPath)
				: () => MoveOntoAbsentDestination(stagedPath, destinationPath);

			try
			{
				if (await SharingViolationRetry.RunAsync(publish, checkPreconditionAsync, cancellationToken).ConfigureAwait(false) is not null)
					return false;

				ApplyUnixFileMode(destinationPath, preservedMode);
				return true;
			}
			catch (FileNotFoundException)
				when (attempt == 0 && options.Mode == AtomicWriteMode.ReplaceOrCreate && replacesExisting && !_primitives.FileExists(destinationPath))
			{
				// The destination was deleted after the probe, so the next pick creates it.
			}
			catch (IOException)
				when (attempt == 0 && options.Mode == AtomicWriteMode.ReplaceOrCreate && !replacesExisting && _primitives.FileExists(destinationPath))
			{
				// The destination was created after the probe, so the next pick replaces it.
			}

			if (checkPreconditionAsync is not null && await checkPreconditionAsync(cancellationToken).ConfigureAwait(false) is not null)
				return false;

			cancellationToken.ThrowIfCancellationRequested();
		}
	}

	// Moves the staged file to a destination that is expected to be absent. A move that fails because the destination exists is reported as
	// such, because it published nothing, where any other error of a publish leaves its state unknown.
	private void MoveOntoAbsentDestination(string stagedPath, string destinationPath)
	{
		try
		{
			_primitives.MoveFile(stagedPath, destinationPath);
		}
		catch (IOException exception) when (IsAlreadyExists(exception))
		{
			throw new DestinationExistsException(exception);
		}
	}

	private static bool IsAlreadyExists(IOException exception)
	{
		return exception.HResult is FileErrorCodes.AlreadyExists or FileErrorCodes.FileExists
			|| (!OperatingSystem.IsWindows() && exception.HResult == FileErrorCodes.UnixAlreadyExists);
	}

	// Presents the precondition to the retry, which reports a declination as a non-null answer. It runs again only after an attempt that
	// published nothing, so an I/O error of its own is wrapped to reach the caller as a failed write and not as an unknown publish.
	private static Func<CancellationToken, Task<object?>>? AsDeclination(Func<CancellationToken, Task<bool>>? checkPreconditionAsync)
	{
		if (checkPreconditionAsync is null)
			return null;

		return async token =>
		{
			try
			{
				return await checkPreconditionAsync(token).ConfigureAwait(false) ? null : s_declined;
			}
			catch (IOException exception)
			{
				throw new PreconditionException(exception);
			}
		};
	}

	// Carries an I/O error of a precondition that ran again, past the catches that classify the publish's own errors.
	private sealed class PreconditionException(IOException exception) : Exception(exception.Message, exception);

	// Carries the exception of a move that found its destination present, past the catches that classify the other errors of a publish.
	private sealed class DestinationExistsException(IOException exception) : IOException(exception.Message, exception);

	// A destination that already contradicts the mode fails before any byte is staged, with the exception a failed publish would carry. A
	// folder contradicts every mode, because no staged file can replace or take the place of one.
	private IOException? CheckDestinationKind(string destinationPath, AtomicWriteMode mode)
	{
		if (Directory.Exists(destinationPath))
			return new IOException($"The destination '{destinationPath}' is a directory.");

		return mode switch
		{
			AtomicWriteMode.CreateNew when _primitives.FileExists(destinationPath) => new IOException(
				$"The destination '{destinationPath}' already exists."
			),

			AtomicWriteMode.ReplaceExisting when !_primitives.FileExists(destinationPath) => new FileNotFoundException(
				$"The destination '{destinationPath}' does not exist.",
				destinationPath
			),

			_ => null,
		};
	}

	// A replace that reports ERROR_UNABLE_TO_MOVE_REPLACEMENT or ERROR_UNABLE_TO_MOVE_REPLACEMENT_2 could not move the staged file onto the
	// destination name. When the name is then free, the new content survives only in the staged file, and the replaced file may wait under the
	// backup name.
	private bool LeftTheReplacementUnmoved(IOException exception, string destinationPath, string stagedPath)
	{
		return exception.HResult is FileErrorCodes.UnableToMoveReplacement or FileErrorCodes.UnableToMoveReplacement2
			&& !_primitives.FileExists(destinationPath)
			&& _primitives.FileExists(stagedPath);
	}

	// Moves the staged file that a failed File.Replace left behind onto the free destination, so the new content is not deleted with the
	// staged file. The move does not observe the caller's token, because a cancellation here would leave the destination missing.
	//
	// A move that finds the destination occupied proves that another writer published a complete file, so the staged file goes with the
	// rest of the cleanup.
	//
	// A lock, or a name that a delete holds pending, is retried while the destination stays absent, because a probe cannot tell a free name
	// from one that a replace of another writer holds absent for a moment.
	//
	// A name that is still free after the retries gets the old file back from the backup path, which ends the write as Failed with the old
	// content in place; when that fails too, the staged file stays and its path is reported.
	private async Task<(AtomicWriteResult Result, bool KeepsStagedFile, bool KeepsBackupFile)> PublishUnmovedReplacementAsync(
		string stagedPath,
		string backupPath,
		string destinationPath,
		IOException replaceException
	)
	{
		DateTime stagedTimeUtc = File.GetLastWriteTimeUtc(stagedPath);

		if (await MoveWhileTheDestinationIsFreeAsync(stagedPath, destinationPath).ConfigureAwait(false) is not { } moveException)
			return (new AtomicWriteResult(AtomicWriteOutcome.Written) { LastWriteTimeUtc = stagedTimeUtc }, false, false);

		var causes = new List<Exception> { replaceException, moveException };

		if (IsDestinationTaken(moveException, destinationPath))
			return (new AtomicWriteResult(AtomicWriteOutcome.PublishStateUnknown, new AggregateException(causes)), false, false);

		bool keepsBackupFile = false;

		if (_primitives.FileExists(backupPath))
		{
			if (await MoveWhileTheDestinationIsFreeAsync(backupPath, destinationPath).ConfigureAwait(false) is not { } restoreException)
				return (new AtomicWriteResult(AtomicWriteOutcome.Failed, new AggregateException(causes)), false, false);

			causes.Add(restoreException);

			if (IsDestinationTaken(restoreException, destinationPath))
				return (new AtomicWriteResult(AtomicWriteOutcome.PublishStateUnknown, new AggregateException(causes)), false, false);

			keepsBackupFile = true;
		}

		return (
			new AtomicWriteResult(AtomicWriteOutcome.PublishStateUnknown, new AggregateException(causes), StagedFilePath: stagedPath),
			true,
			keepsBackupFile
		);
	}

	// Moves a file onto the destination and returns the failure that the retries did not cure, or null when the move succeeded.
	private async Task<Exception?> MoveWhileTheDestinationIsFreeAsync(string sourcePath, string destinationPath)
	{
		try
		{
			await SharingViolationRetry
				.RunAsync(
					() => _primitives.MoveFile(sourcePath, destinationPath),
					isTransient: exception => IsFailureOfAFreeDestination(exception, destinationPath),
					CancellationToken.None
				)
				.ConfigureAwait(false);

			return null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return exception;
		}
	}

	// An already-exists error proves that the destination is occupied by a complete file. Any other failure leaves the question to a probe,
	// which runs after the retries.
	private bool IsDestinationTaken(Exception moveException, string destinationPath) =>
		(moveException is IOException io && IsAlreadyExists(io)) || _primitives.FileExists(destinationPath);

	// A failure of the move that another attempt can cure while nothing occupies the destination: a lock, or a name that a delete holds pending
	// and that answers access denied. Any other failure, an occupied destination included, is final.
	private bool IsFailureOfAFreeDestination(Exception exception, string destinationPath)
	{
		bool transient = exception is UnauthorizedAccessException || (exception is IOException io && SharingViolationRetry.IsSharingViolation(io));
		return transient && !_primitives.FileExists(destinationPath);
	}

	// Removes a file the write created, retrying a sharing or lock violation such as a scanner's brief hold. The cleanup does not observe the
	// caller's token, and it is best effort: a holder that outlasts the retries leaves the file behind rather than masking the operation's result.
	private async Task DeleteBestEffortAsync(string path)
	{
		try
		{
			await SharingViolationRetry.RunAsync(() => _primitives.DeleteFile(path), CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception)
		{
			// Cleanup is best effort and must not mask the original failure.
		}
	}

	// Stages the content in the chosen path and flushes it to the physical device. Without the flush a power loss can leave a zero-length
	// destination behind a write that already reported success.
	//
	// On a Unix-like system the file is created with the permission bits of the destination; the special bits stay out of the creation mode
	// because the publish restores them with the rest. On Windows the file is created with the access control list of the destination.
	//
	// Returns the time of the staged file, which is that of the content once it is published.
	private static async Task<DateTime> StageAsync(
		string stagedPath,
		Func<Stream, CancellationToken, Task> writeContentAsync,
		DateTime? lastWriteTimeUtc,
		UnixFileMode? destinationMode,
		FileSecurity? destinationSecurity,
		CancellationToken cancellationToken
	)
	{
		var streamOptions = new FileStreamOptions
		{
			Mode = FileMode.CreateNew,
			Access = FileAccess.Write,
			Share = FileShare.None,
			BufferSize = 64 * 1024,
			Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
		};

		if (destinationMode is { } mode && !OperatingSystem.IsWindows())
			streamOptions.UnixCreateMode = mode & PermissionBits;

		FileStream stream =
			OperatingSystem.IsWindows() && destinationSecurity is not null
				? CreateWithAccessControl(stagedPath, streamOptions, destinationSecurity)
				: new FileStream(stagedPath, streamOptions);

		await using (stream.ConfigureAwait(false))
		{
			await writeContentAsync(stream, cancellationToken).ConfigureAwait(false);
			stream.Flush(flushToDisk: true);
		}

		// The stamp goes on the staged file, so the publish carries it and the destination never shows the time of the staging.
		if (lastWriteTimeUtc is { } stamp)
			File.SetLastWriteTimeUtc(stagedPath, stamp);

		return File.GetLastWriteTimeUtc(stagedPath);
	}

	// Returns the destination file mode when it can be preserved across a replacement: only an existing file on a Unix-like system has one,
	// and a failed probe, including the probe of a file that is absent, falls back to the default mode of the replacement file instead of
	// failing the write.
	private static UnixFileMode? CaptureUnixFileMode(string destinationPath, bool destinationExists)
	{
		if (!destinationExists || OperatingSystem.IsWindows())
			return null;

		try
		{
			return File.GetUnixFileMode(destinationPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
		{
			return null;
		}
	}

	// Returns the access control list of the destination, with the entries it inherits made explicit and its inheritance cut, so a file created with
	// it holds exactly these entries.
	//
	// Only an existing file on Windows has one that is carried, and a failed read, including the read of a file that is absent, falls back to the
	// entries that the folder grants instead of failing the write.
	private static FileSecurity? CaptureWindowsAccessControl(string destinationPath, bool destinationExists)
	{
		if (!destinationExists || !OperatingSystem.IsWindows())
			return null;

		try
		{
			FileSecurity security = new FileInfo(destinationPath).GetAccessControl(AccessControlSections.Access);

			security.SetAccessRuleProtection(isProtected: true, preserveInheritance: true);

			return security;
		}
		catch (Exception exception)
			when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException or InvalidOperationException)
		{
			return null;
		}
	}

	// Creates the staged file with the access control list, so the entries stand before any content is written; a list that the system refuses
	// leaves the file to the entries of its folder.
	[SupportedOSPlatform("windows")]
	private static FileStream CreateWithAccessControl(string stagedPath, FileStreamOptions streamOptions, FileSecurity security)
	{
		try
		{
			return new FileInfo(stagedPath).Create(
				mode: FileMode.CreateNew,
				rights: FileSystemRights.Write | FileSystemRights.Synchronize,
				share: FileShare.None,
				bufferSize: streamOptions.BufferSize,
				options: streamOptions.Options,
				fileSecurity: security
			);
		}
		catch (Exception exception) when (exception is UnauthorizedAccessException or ArgumentException or InvalidOperationException)
		{
			return new FileStream(stagedPath, streamOptions);
		}
	}

	// Re-applies the captured mode best-effort: the replacement itself already succeeded, so a mode restore failure must not turn a
	// completed write into a reported failure.
	private static void ApplyUnixFileMode(string destinationPath, UnixFileMode? mode)
	{
		if (mode is not { } fileMode || OperatingSystem.IsWindows())
			return;

		try
		{
			File.SetUnixFileMode(destinationPath, fileMode);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
	}
}
