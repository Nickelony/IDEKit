using System.IO.Compression;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.ArchiveExtraction;

/// <summary>
/// Reads zip archives (the one format of this version) and extracts their entries into a folder, confined to that folder,
/// asynchronously, with progress and cancellation.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Every target path is resolved by <see cref="ConfinedPathResolver.Resolve"/> before anything is written, so an archive with an entry
/// that escapes the folder extracts nothing at all, and not even the folder is created for it.
/// </description>
/// </item>
/// <item>
/// <description>
/// Each file is staged beside its target and published by <see cref="AtomicFileWriter"/>, so a cancellation or a failure
/// (a damaged entry, a full disk) leaves the file that was there, or no file, and never a half-written one. The entry keeps
/// its modification time.
/// </description>
/// </item>
/// <item>
/// <description>
/// A file entry that would replace the target folder itself is refused with the rest, before anything is written.
/// </description>
/// </item>
/// <item>
/// <description>
/// Opening the archives (the <see cref="ZipArchive"/> constructor reads the central directory of each zip file),
/// planning every entry (the <see cref="ArchiveExtractionOptions.ShouldExtract"/> callback runs
/// for each of them) and creating the destination folder run on the calling thread before the first await,
/// and so do the entries that come before the first file copy. After that only the copy of the entries is asynchronous,
/// and the rest of the work of an entry runs on the thread that resumes. A UI caller that opens large archives
/// on a slow drive wraps the call in <c>Task.Run</c>.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class ArchiveExtractor
{
	private readonly AtomicFileWriter _writer;

	/// <summary>Creates an extractor that publishes through an atomic writer on the local file system.</summary>
	public ArchiveExtractor()
		: this(new AtomicFileWriter()) { }

	/// <summary>Creates an extractor that publishes through the given writer.</summary>
	/// <param name="writer">The writer that stages and publishes each file.</param>
	/// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
	public ArchiveExtractor(AtomicFileWriter writer)
	{
		ArgumentNullException.ThrowIfNull(writer);
		_writer = writer;
	}

	/// <summary>Extracts the entries of already opened archives into a folder.</summary>
	/// <param name="entries">The entries, which stay valid until the call returns; the caller disposes their archive.</param>
	/// <param name="destinationFolderPath">The folder to extract into, which is created when it is absent.</param>
	/// <param name="options">How to write the entries, or <see langword="null"/> for <see cref="ArchiveExtractionOptions.Default"/>.</param>
	/// <param name="progress">Receives the progress after each entry, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A token that can cancel the extraction.</param>
	/// <returns>What was written.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="entries"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="destinationFolderPath"/> is blank.</exception>
	/// <exception cref="InvalidDataException">
	/// An entry would be written outside the folder, has a name of only whitespace or a name that no path can hold, a
	/// file entry would replace the folder, or the data of an entry is damaged.
	/// </exception>
	/// <exception cref="OperationCanceledException">The token was canceled.</exception>
	/// <exception cref="IOException">A file could not be written.</exception>
	/// <exception cref="AtomicWriteException">
	/// A file may or may not have been written, such as when a replace raised an error that does not say whether it
	/// took effect, or a write failed for a reason other than an I/O or access error. The type derives from
	/// <see cref="IOException"/>, and the extraction does not wrap it, so a host can filter on its
	/// <see cref="AtomicWriteException.Outcome"/>.
	/// </exception>
	/// <exception cref="UnauthorizedAccessException">The system refused to write a file.</exception>
	/// <remarks>
	/// A cancellation or a failure keeps the files that were extracted before it; the file in progress is not left partial.
	/// An entry whose path is empty once <see cref="ArchiveExtractionOptions.PathPrefixToTrim"/> is removed, such as
	/// the folder entry of the prefix itself, is skipped and counts as processed.
	/// </remarks>
	public async Task<ArchiveExtractionResult> ExtractAsync(
		IEnumerable<ZipArchiveEntry> entries,
		string destinationFolderPath,
		ArchiveExtractionOptions? options = null,
		IProgress<ArchiveExtractionProgress>? progress = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(entries);
		ArgumentException.ThrowIfNullOrWhiteSpace(destinationFolderPath);

		options ??= ArchiveExtractionOptions.Default;

		List<PlannedEntry> plan = Plan(entries, destinationFolderPath, options);

		cancellationToken.ThrowIfCancellationRequested();

		_ = Directory.CreateDirectory(destinationFolderPath);

		int written = 0;
		int skipped = 0;
		int folders = 0;
		int processed = 0;

		foreach (PlannedEntry planned in plan)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (planned.TargetPath is not null)
			{
				if (planned.IsDirectory)
				{
					folders += CountMissingFolders(planned.TargetPath);
					_ = Directory.CreateDirectory(planned.TargetPath);
				}
				else
				{
					// The file creates the folders that its path needs, which a later folder entry of the same path then finds in place.
					int missing = CountMissingFolders(Path.GetDirectoryName(planned.TargetPath));

					if (await ExtractFileAsync(planned.Entry, planned.TargetPath, options.Overwrite, cancellationToken).ConfigureAwait(false))
						written++;
					else
						skipped++;

					folders += missing;
				}
			}

			processed++;
			progress?.Report(new ArchiveExtractionProgress(processed, plan.Count, planned.Entry.FullName));
		}

		return new ArchiveExtractionResult(written, skipped, folders);
	}

	/// <summary>Opens the archives, which are zip files in this version, extracts all their entries into a folder, and disposes them.</summary>
	/// <param name="archivePaths">The archives, extracted in order, so an entry of a later file replaces one of an earlier file.</param>
	/// <param name="destinationFolderPath">The folder to extract into, which is created when it is absent.</param>
	/// <param name="options">How to write the entries, or <see langword="null"/> for <see cref="ArchiveExtractionOptions.Default"/>.</param>
	/// <param name="progress">Receives the progress after each entry, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A token that can cancel the extraction.</param>
	/// <returns>What was written.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="archivePaths"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="destinationFolderPath"/> is blank.</exception>
	/// <exception cref="FileNotFoundException">An archive is not there.</exception>
	/// <exception cref="DirectoryNotFoundException">The folder of an archive is not there.</exception>
	/// <exception cref="IOException">An archive cannot be opened, or a file cannot be written.</exception>
	/// <exception cref="AtomicWriteException">A file was not written, as <see cref="ExtractAsync"/> says.</exception>
	/// <exception cref="UnauthorizedAccessException">
	/// The system refused to open an archive or to write a file.
	/// </exception>
	/// <exception cref="InvalidDataException">
	/// A file is not an archive of a format this version reads, or an entry is refused as <see cref="ExtractAsync"/> says.
	/// </exception>
	/// <exception cref="OperationCanceledException">The token was canceled.</exception>
	public async Task<ArchiveExtractionResult> ExtractArchivesAsync(
		IReadOnlyList<string> archivePaths,
		string destinationFolderPath,
		ArchiveExtractionOptions? options = null,
		IProgress<ArchiveExtractionProgress>? progress = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(archivePaths);
		ArgumentException.ThrowIfNullOrWhiteSpace(destinationFolderPath);

		var archives = new List<ZipArchive>();

		try
		{
			foreach (string path in archivePaths)
				archives.Add(OpenArchive(path));

			return await ExtractAsync(
					archives.SelectMany(static archive => archive.Entries),
					destinationFolderPath,
					options,
					progress,
					cancellationToken
				)
				.ConfigureAwait(false);
		}
		finally
		{
			foreach (ZipArchive archive in archives)
				archive.Dispose();
		}
	}

	private static ZipArchive OpenArchive(string path)
	{
		var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

		try
		{
			return new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
		}
		catch (InvalidDataException exception)
		{
			stream.Dispose();

			throw new InvalidDataException($"The archive '{Path.GetFileName(path)}' is not a valid zip file: {exception.Message}", exception);
		}
	}

	private static List<PlannedEntry> Plan(IEnumerable<ZipArchiveEntry> entries, string destinationFolderPath, ArchiveExtractionOptions options)
	{
		var plan = new List<PlannedEntry>();

		foreach (ZipArchiveEntry entry in entries)
		{
			string relativePath = TrimPathPrefix(entry.FullName, options.PathPrefixToTrim);
			bool isExtracted = !string.IsNullOrEmpty(relativePath) && (options.ShouldExtract?.Invoke(relativePath) ?? true);
			string? targetPath = isExtracted ? PlanTarget(entry, destinationFolderPath, relativePath) : null;

			plan.Add(new PlannedEntry(entry, targetPath, IsDirectory(entry)));
		}

		return plan;
	}

	// A folder entry can be the target folder itself ("./"); a file entry cannot, because it would replace the folder.
	private static string PlanTarget(ZipArchiveEntry entry, string destinationFolderPath, string relativePath)
	{
		string fullPath = ConfinedPathResolver.Resolve(destinationFolderPath, relativePath);
		string target = LocalPath.Normalize(destinationFolderPath);

		if (!IsDirectory(entry) && string.Equals(fullPath, target, LocalPathComparisonPolicy.ForCurrentPlatform.Comparison))
			throw new InvalidDataException($"The archive entry '{relativePath}' is a file that would replace the target folder '{target}'.");

		return fullPath;
	}

	private static bool IsDirectory(ZipArchiveEntry entry) => entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');

	private static string TrimPathPrefix(string fullPath, string? pathPrefixToTrim)
	{
		if (string.IsNullOrEmpty(pathPrefixToTrim))
			return fullPath;

		if (fullPath.StartsWith(pathPrefixToTrim, StringComparison.OrdinalIgnoreCase))
			return fullPath[pathPrefixToTrim.Length..];

		// The entry is outside of the prefix, so only its file name is kept.
		return Path.GetFileName(fullPath);
	}

	// The folders on the path to a folder that do not exist yet, which is what creating the folder makes.
	private static int CountMissingFolders(string? folderPath)
	{
		int missing = 0;

		for (string? current = folderPath; current is { Length: > 0 } && !Directory.Exists(current); current = Path.GetDirectoryName(current))
			missing++;

		return missing;
	}

	// Returns false when the file was left alone.
	private async Task<bool> ExtractFileAsync(ZipArchiveEntry entry, string targetPath, bool overwrite, CancellationToken cancellationToken)
	{
		if (!overwrite && File.Exists(targetPath))
			return false;

		if (Path.GetDirectoryName(targetPath) is { Length: > 0 } folder)
			_ = Directory.CreateDirectory(folder);

		AtomicWriteResult result = await _writer
			.WriteStreamAsync(
				targetPath,
				async (staged, token) =>
				{
					Stream source = entry.Open();
					await using (source.ConfigureAwait(false))
					{
						await source.CopyToAsync(staged, token).ConfigureAwait(false);
					}
				},
				new AtomicWriteOptions { LastWriteTimeUtc = entry.LastWriteTime.UtcDateTime },
				cancellationToken
			)
			.ConfigureAwait(false);

		result.ThrowIfNotWritten(targetPath, cancellationToken);

		return true;
	}

	private sealed record PlannedEntry(ZipArchiveEntry Entry, string? TargetPath, bool IsDirectory);
}
