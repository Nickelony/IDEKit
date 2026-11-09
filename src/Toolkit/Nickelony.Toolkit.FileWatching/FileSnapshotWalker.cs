using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.IO.Enumeration;
using System.Security.Cryptography;

namespace Nickelony.Toolkit.FileWatching;

/// <summary>Reads the files that the watch specifications select under one root folder into snapshot entries.</summary>
/// <remarks>
/// The walk follows the watch specifications and includes hidden and system files because the file-system
/// watcher observes them as well; every entry that carries the reparse-point attribute is excluded because a symbolic link or a junction
/// can loop or lead out of the root. The exclusion goes by the attribute, so it also drops a cloud-sync placeholder or a deduplicated file,
/// which Windows marks with it. Enumeration problems such as a directory that disappears mid-walk are contained and reported at debug level,
/// so a walk does not throw for file-system races.
/// </remarks>
internal sealed class FileSnapshotWalker
{
	/// <summary>
	/// The number of leading and trailing bytes sampled into the content fingerprint of a file that is too large to hash in full, so the fingerprint
	/// cost stays constant instead of reading a multi-megabyte file on the dispatch path.
	/// </summary>
	private const int FingerprintSampleLength = 8 * 1024;

	// Enumeration options for a literal (wildcard-free) filter that recurses: the filter is not a wildcard, so the
	// walk enumerates every file and the specification's own matcher selects the copies. The options mirror the
	// per-specification options so a recursive literal walk and a recursive wildcard walk skip the same
	// inaccessible and reparse-point entries.
	private static readonly EnumerationOptions s_recursiveLiteralEnumerationOptions = new()
	{
		IgnoreInaccessible = true,
		RecurseSubdirectories = true,
		ReturnSpecialDirectories = false,
		AttributesToSkip = FileAttributes.ReparsePoint,
	};

	private readonly ILogger _logger;
	private readonly string _rootFolderPath;
	private readonly ReadOnlyCollection<FileWatchSpecification> _watchSpecifications;
	private readonly LocalPathComparisonPolicy _pathComparison;

	// Enumeration options for the wildcard specifications, precomputed in the constructor. EnumerationOptions is
	// immutable once configured and Directory.EnumerateFiles does not mutate it, so a walk must not rebuild a
	// fresh instance per specification per walk; a non-wildcard specification has no options because its filter
	// names a single path instead of a search pattern.
	private readonly EnumerationOptions?[] _enumerationOptions;

	/// <param name="rootFolderPath">The root folder whose files are walked.</param>
	/// <param name="watchSpecifications">The validated file patterns that select the files. The list is copied on assignment.</param>
	/// <param name="pathComparison">The comparison that decides which paths are one file.</param>
	/// <param name="logger">The logger instance.</param>
	internal FileSnapshotWalker(
		string rootFolderPath,
		IReadOnlyList<FileWatchSpecification> watchSpecifications,
		LocalPathComparisonPolicy pathComparison,
		ILogger logger
	)
	{
		_rootFolderPath = rootFolderPath;
		_pathComparison = pathComparison;
		_logger = logger;
		_watchSpecifications = Array.AsReadOnly([.. watchSpecifications]);
		_enumerationOptions = new EnumerationOptions?[_watchSpecifications.Count];

		for (int i = 0; i < _watchSpecifications.Count; i++)
		{
			FileWatchSpecification specification = _watchSpecifications[i];

			if (specification.Filter.IndexOfAny(['*', '?']) < 0)
				continue;

			_enumerationOptions[i] = new EnumerationOptions
			{
				IgnoreInaccessible = true,
				RecurseSubdirectories = specification.IncludeSubdirectories,
				ReturnSpecialDirectories = false,
				// Hidden and system files are captured because the file-system watcher observes them; reparse points
				// are skipped so the walk cannot escape the root folder through symbolic links or junctions.
				AttributesToSkip = FileAttributes.ReparsePoint,
				// The walk must apply the same simple wildcard grammar the watch specification matcher uses, so the
				// walked scope and the forwarded-event scope cannot disagree on exotic patterns.
				MatchType = MatchType.Simple,
			};
		}
	}

	/// <summary>Determines whether the root folder exists.</summary>
	/// <returns><see langword="true"/> when the root exists; otherwise, <see langword="false"/>.</returns>
	internal bool RootExists() => Directory.Exists(_rootFolderPath);

	/// <summary>Walks the root folder and reads every file that a watch specification selects.</summary>
	/// <param name="cancellationToken">A token that can cancel the walk. It is observed before each file is read.</param>
	/// <param name="fingerprintCache">
	/// The held snapshot whose fingerprints an unchanged file may reuse, or <see langword="null"/> to fingerprint every file.
	/// </param>
	/// <returns>A new snapshot, keyed by normalized path; empty when the root does not exist.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	internal Dictionary<string, FileSnapshotEntry> Walk(CancellationToken cancellationToken, FingerprintCache? fingerprintCache = null)
	{
		var snapshot = new Dictionary<string, FileSnapshotEntry>(_pathComparison.Comparer);

		if (!RootExists())
			return snapshot;

		for (int i = 0; i < _watchSpecifications.Count; i++)
		{
			WalkSpecification(
				snapshot,
				watchSpecification: _watchSpecifications[i],
				enumerationOptions: _enumerationOptions[i],
				fingerprintCache,
				cancellationToken
			);
		}

		return snapshot;
	}

	/// <summary>Creates one snapshot entry for a normalized path.</summary>
	/// <param name="normalizedPath">The normalized file path.</param>
	/// <param name="entry">Receives the snapshot entry when the path exists.</param>
	/// <param name="logger">The logger used for unexpected read failures.</param>
	/// <returns><see langword="true"/> when an entry was read; otherwise, <see langword="false"/>.</returns>
	internal static bool TryCreateEntry(string normalizedPath, out FileSnapshotEntry entry, ILogger? logger = null)
	{
		entry = default;

		try
		{
			FileAttributes attributes = File.GetAttributes(normalizedPath);

			// Reparse points (symbolic links and junctions) are excluded from the tracked snapshot on every
			// read path, matching the walk's AttributesToSkip filter, so a tracked entry agrees with a later full walk.
			if ((attributes & FileAttributes.ReparsePoint) != 0)
				return false;

			if ((attributes & FileAttributes.Directory) != 0)
			{
				var directoryInfo = new DirectoryInfo(normalizedPath);

				entry = new FileSnapshotEntry(
					IsDirectory: true,
					LastWriteUtcTicks: directoryInfo.LastWriteTimeUtc.Ticks,
					Length: 0,
					ContentFingerprint: 0
				);

				return true;
			}

			var fileInfo = new FileInfo(normalizedPath);

			entry = ReadFileEntry(normalizedPath, fileInfo.LastWriteTimeUtc.Ticks, fileInfo.Length);

			return true;
		}
		catch (Exception exception)
		{
			logger?.LogDebug(exception, "Failed to capture a snapshot entry for '{Path}'.", normalizedPath);
		}

		return false;
	}

	/// <summary>Determines whether a normalized path is missing from the file system.</summary>
	/// <param name="normalizedPath">The normalized file path.</param>
	/// <param name="isMissing">Receives whether the path does not exist.</param>
	/// <param name="logger">The logger used for unexpected access failures.</param>
	/// <returns><see langword="true"/> when the missing state was resolved; otherwise, <see langword="false"/>.</returns>
	internal static bool TryDeterminePathMissing(string normalizedPath, out bool isMissing, ILogger? logger = null)
	{
		isMissing = false;

		try
		{
			_ = File.GetAttributes(normalizedPath);
			return true;
		}
		catch (DirectoryNotFoundException)
		{
			isMissing = true;
			return true;
		}
		catch (FileNotFoundException)
		{
			isMissing = true;
			return true;
		}
		catch (Exception exception)
		{
			logger?.LogDebug(exception, "Failed to determine whether the file path '{Path}' is missing.", normalizedPath);
			return false;
		}
	}

	/// <summary>Determines whether a normalized path is provably missing from the file system.</summary>
	/// <param name="normalizedPath">The normalized file path.</param>
	/// <returns>
	/// <see langword="true"/> when the path does not exist; <see langword="false"/> when it exists or its state could not be resolved.
	/// </returns>
	internal static bool IsPathMissing(string normalizedPath) => TryDeterminePathMissing(normalizedPath, out bool isMissing) && isMissing;

	private void WalkSpecification(
		Dictionary<string, FileSnapshotEntry> snapshot,
		FileWatchSpecification watchSpecification,
		EnumerationOptions? enumerationOptions,
		FingerprintCache? fingerprintCache,
		CancellationToken cancellationToken
	)
	{
		cancellationToken.ThrowIfCancellationRequested();

		try
		{
			if (enumerationOptions is null)
			{
				// A literal filter that does not recurse addresses exactly one root-level file.
				if (!watchSpecification.IncludeSubdirectories)
				{
					AddSinglePath(snapshot, Path.Combine(_rootFolderPath, watchSpecification.Filter));
					return;
				}

				// A literal filter that recurses makes the watcher observe a copy in any subdirectory, so the walk
				// must record every matching copy too. Otherwise a recovery snapshot would omit them and a delta would
				// report the subdirectory copies as deleted.
				foreach (WalkedFile file in EnumerateFiles("*", s_recursiveLiteralEnumerationOptions))
				{
					cancellationToken.ThrowIfCancellationRequested();

					if (watchSpecification.MatchesFileName(file.Path, _pathComparison))
						AddWalkedFile(snapshot, file, fingerprintCache);
				}

				return;
			}

			foreach (WalkedFile file in EnumerateFiles(watchSpecification.Filter, enumerationOptions))
			{
				cancellationToken.ThrowIfCancellationRequested();
				AddWalkedFile(snapshot, file, fingerprintCache);
			}
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// Enumeration races (a directory removed mid-walk) and access failures are contained here so watcher
			// start and recovery never fail because of file-system churn; the next walk picks the state up.
			_logger.LogDebug(
				exception,
				"Failed to enumerate files for filter '{Filter}' under '{RootFolder}'.",
				watchSpecification.Filter,
				_rootFolderPath
			);
		}
	}

	// Enumerates the files that match a simple wildcard filter with the filtering Directory.EnumerateFiles applies,
	// and reads each file's length and last write time from the directory entry instead of statting the path.
	private FileSystemEnumerable<WalkedFile> EnumerateFiles(string filter, EnumerationOptions enumerationOptions)
	{
		bool ignoreCase =
			enumerationOptions.MatchCasing == MatchCasing.CaseInsensitive
			|| (enumerationOptions.MatchCasing == MatchCasing.PlatformDefault && IsPlatformCaseInsensitive);

		return new FileSystemEnumerable<WalkedFile>(
			_rootFolderPath,
			static (ref FileSystemEntry entry) => new WalkedFile(entry.ToFullPath(), entry.Length, entry.LastWriteTimeUtc.UtcTicks),
			enumerationOptions
		)
		{
			ShouldIncludePredicate = (ref FileSystemEntry entry) =>
				!entry.IsDirectory && FileSystemName.MatchesSimpleExpression(filter, entry.FileName, ignoreCase),
		};
	}

	private static bool IsPlatformCaseInsensitive =>
		OperatingSystem.IsWindows()
		|| OperatingSystem.IsMacOS()
		|| OperatingSystem.IsIOS()
		|| OperatingSystem.IsTvOS()
		|| OperatingSystem.IsMacCatalyst();

	// A literal, non-recursive specification addresses one path, which is read with a stat because no enumeration produced it.
	private void AddSinglePath(Dictionary<string, FileSnapshotEntry> snapshot, string path)
	{
		if (!LocalPath.TryNormalize(path, out string normalizedPath))
			return;

		// Two specifications can select one file; the first entry stands, so the file is read once.
		if (snapshot.ContainsKey(normalizedPath))
			return;

		if (TryCreateEntry(normalizedPath, out FileSnapshotEntry entry, _logger))
			snapshot[normalizedPath] = entry;
	}

	private void AddWalkedFile(Dictionary<string, FileSnapshotEntry> snapshot, WalkedFile file, FingerprintCache? fingerprintCache)
	{
		if (!LocalPath.TryNormalize(file.Path, out string normalizedPath))
			return;

		// Two specifications can select one file; the first entry stands, so the file is read once.
		if (snapshot.ContainsKey(normalizedPath))
			return;

		try
		{
			snapshot[normalizedPath] = CreateWalkedFileEntry(
				normalizedPath,
				lastWriteUtcTicks: file.LastWriteUtcTicks,
				length: file.Length,
				fingerprintCache
			);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			_logger.LogDebug(exception, "Failed to capture a snapshot entry for '{Path}'.", normalizedPath);
		}
	}

	// Builds a file entry from the length and last write time that the directory enumeration reported. An unchanged
	// file reuses its held fingerprint when the reuse rule allows it; any other file is opened and fingerprinted.
	// On Windows the enumeration reads the directory index, which NTFS updates lazily for a file written through a
	// handle that is still open, so a reuse candidate is confirmed with a stat of the file first, and ReadFileEntry
	// records the length and write time of the handle it fingerprints. On Unix the enumeration's metadata comes from
	// lstat and is current.
	private static FileSnapshotEntry CreateWalkedFileEntry(
		string normalizedPath,
		long lastWriteUtcTicks,
		long length,
		FingerprintCache? fingerprintCache
	)
	{
		if (
			fingerprintCache is { } reuse
			&& reuse.TryGetFingerprint(normalizedPath, lastWriteUtcTicks, length, fingerprint: out ulong heldFingerprint)
		)
		{
			if (!OperatingSystem.IsWindows())
				return new FileSnapshotEntry(IsDirectory: false, lastWriteUtcTicks, length, ContentFingerprint: heldFingerprint);

			var fileInfo = new FileInfo(normalizedPath);

			long statLastWriteUtcTicks = fileInfo.LastWriteTimeUtc.Ticks;
			long statLength = fileInfo.Length;

			if (statLastWriteUtcTicks == lastWriteUtcTicks && statLength == length)
				return new FileSnapshotEntry(IsDirectory: false, lastWriteUtcTicks, length, ContentFingerprint: heldFingerprint);

			lastWriteUtcTicks = statLastWriteUtcTicks;
			length = statLength;
		}

		return ReadFileEntry(normalizedPath, lastWriteUtcTicks, length);
	}

	/// <summary>One file as the enumeration reports it, before its content fingerprint is read.</summary>
	private readonly record struct WalkedFile(string Path, long Length, long LastWriteUtcTicks);

	/// <summary>Opens one file and builds its snapshot entry with a compact content fingerprint.</summary>
	/// <param name="normalizedPath">The normalized file path.</param>
	/// <param name="lastWriteUtcTicks">The last write time to record on a platform whose file metadata is current.</param>
	/// <param name="length">The length to record on a platform whose file metadata is current.</param>
	/// <returns>The entry; on Windows it records the length and last write time of the opened handle instead of the arguments.</returns>
	/// <remarks>
	/// The fingerprint disambiguates entries whose timestamp and length are equal, for example when a file
	/// is rewritten twice within one file-system timestamp tick. It is computed for every created or changed path, because a tracked entry
	/// must stay comparable with a fresh full walk of the same content; skipping the read would make them disagree and report a spurious change.
	/// A file up to twice <see cref="FingerprintSampleLength"/> is hashed in full; a larger file is hashed from a bounded head and tail sample, which
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/FileWatchingGuide.md#the-snapshot-tracker">the file-watching guide</see> explains.
	/// </remarks>
	private static FileSnapshotEntry ReadFileEntry(string normalizedPath, long lastWriteUtcTicks, long length)
	{
		// A writer or a deleter that holds the file must not drop its entry from the snapshot.
		using var stream = new FileStream(
			path: normalizedPath,
			mode: FileMode.Open,
			access: FileAccess.Read,
			share: FileShare.ReadWrite | FileShare.Delete,
			bufferSize: 4096,
			options: FileOptions.SequentialScan
		);

		// One open serves the fingerprint and the metadata, so consecutive captures of a file held open for writing agree
		// even while the directory index keeps the length and time of an earlier write.
		if (OperatingSystem.IsWindows())
		{
			length = stream.Length;
			lastWriteUtcTicks = File.GetLastWriteTimeUtc(stream.SafeFileHandle).Ticks;
		}

		byte[] hash = stream.Length <= FingerprintSampleLength * 2 ? SHA256.HashData(stream) : HashHeadAndTailFingerprint(stream);

		return new FileSnapshotEntry(
			IsDirectory: false,
			lastWriteUtcTicks,
			length,
			ContentFingerprint: BinaryPrimitives.ReadUInt64LittleEndian(hash.AsSpan(0, sizeof(ulong)))
		);
	}

	/// <summary>Hashes a bounded head and tail sample of a file that is too large to hash in full.</summary>
	/// <param name="stream">The readable file stream, positioned anywhere.</param>
	/// <returns>The SHA-256 hash of the concatenated head and tail samples.</returns>
	private static byte[] HashHeadAndTailFingerprint(FileStream stream)
	{
		byte[] sample = new byte[FingerprintSampleLength * 2];

		stream.ReadExactly(sample, 0, FingerprintSampleLength);
		stream.Seek(-FingerprintSampleLength, SeekOrigin.End);
		stream.ReadExactly(sample, FingerprintSampleLength, FingerprintSampleLength);

		return SHA256.HashData(sample);
	}
}
