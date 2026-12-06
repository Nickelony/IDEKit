using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>Persists ordered line numbers to a sidecar file next to a document.</summary>
/// <remarks>
/// Entries are one-based line numbers, one per line, written as UTF-8 without a byte-order mark and byte-identical
/// on every platform; reads honor a byte-order mark. A save writes through <see cref="AtomicFileWriter"/>,
/// so the sidecar holds the old or the complete new numbers after a failed write, a crash or a power loss.
/// No cross-process coordination is provided and all I/O is synchronous and blocking.
/// </remarks>
internal static class SidecarLineFile
{
	/// <summary>
	/// Writes the one-based line numbers to the sidecar of a document, or deletes the sidecar when the set is empty.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the sidecar file was written, or when an empty set deleted it or found
	/// none to delete; <see langword="false"/> when the file path is blank or unusable, or the file operation fails
	/// with an I/O, authorization, or path error.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="sidecarExtension"/> does not form a usable file extension.
	/// </exception>
	/// <remarks>
	/// The extension takes a leading dot or none (for example <c>".bkmrk"</c>) and is validated before the path.
	/// An empty set deletes the sidecar (deleting a missing one is not an error), while a non-empty set with no number
	/// at or above one is a caller bug: the save fails and the existing sidecar is left untouched.
	/// </remarks>
	internal static bool Save(string filePath, IEnumerable<int> lineNumbers, string sidecarExtension, ILogger? logger = null) =>
		SaveWithFileSystem(filePath, lineNumbers, sidecarExtension, fileSystem: SidecarFileSystem.Default, logger);

	/// <summary>
	/// Saves the supplied line numbers through an injected file-operations implementation, so the failure mapping
	/// can be exercised without a platform-specific file-system failure.
	/// </summary>
	internal static bool SaveWithFileSystem(
		string filePath,
		IEnumerable<int> lineNumbers,
		string sidecarExtension,
		ISidecarFileSystem fileSystem,
		ILogger? logger = null
	)
	{
		ValidateExtension(sidecarExtension);

		logger ??= NullLogger.Instance;

		if (string.IsNullOrWhiteSpace(filePath) || Path.EndsInDirectorySeparator(filePath))
			return false;

		// The enumeration is read exactly once, so a lazy caller sequence cannot be consumed twice. An empty set clears the sidecar, while a
		// non-empty set whose entries are all invalid is a caller bug that must not delete saved lines.
		if (BookmarkLineNormalizer.Normalize(lineNumbers) is not { } orderedLineNumbers)
			return false;

		string sidecarPath = GetSidecarPath(filePath, sidecarExtension);

		if (orderedLineNumbers.Length > 0)
			return TryReplaceSidecar(sidecarPath, orderedLineNumbers, fileSystem, logger);

		try
		{
			// Deleting a missing sidecar is a no-op, so no existence check is needed; a folder at
			// the sidecar path fails and is reported as a failed operation, matching the write path.
			fileSystem.Delete(sidecarPath);
			return true;
		}
		catch (Exception exception) when (IsRecoverableFileError(exception))
		{
			logger.LogWarning(exception, "The bookmarks sidecar {SidecarPath} could not be deleted, so the save failed.", sidecarPath);
			return false;
		}
	}

	/// <summary>
	/// Replaces the sidecar through an atomic write, so a failed write leaves the previous contents whole;
	/// any outcome other than a completed write is a failed save.
	/// </summary>
	/// <remarks>
	/// A staged file that the writer kept holds the only copy of lines that stay in memory and that the next
	/// save writes again, so it is deleted and does not stay in the folder of the document.
	/// </remarks>
	private static bool TryReplaceSidecar(string sidecarPath, IReadOnlyList<int> orderedLineNumbers, ISidecarFileSystem fileSystem, ILogger logger)
	{
		try
		{
			AtomicWriteResult result = fileSystem.WriteAllText(sidecarPath, SidecarLineSerializer.Serialize(orderedLineNumbers));

			if (result.Outcome is AtomicWriteOutcome.Written)
				return true;

			logger.LogWarning(result.Exception, "The bookmarks sidecar {SidecarPath} was not written: {Outcome}.", sidecarPath, result.Outcome);

			if (result.StagedFilePath is { } stagedPath)
				fileSystem.Delete(stagedPath);

			return false;
		}
		catch (Exception exception) when (IsRecoverableFileError(exception))
		{
			logger.LogWarning(exception, "The bookmarks sidecar {SidecarPath} could not be written.", sidecarPath);
			return false;
		}
	}

	/// <summary>
	/// Determines whether a file operation failed because of the path, the file system, or missing permissions,
	/// which callers report as a failed operation instead of an exception.
	/// </summary>
	private static bool IsRecoverableFileError(Exception exception) =>
		exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

	/// <summary>
	/// Attempts to restore the line numbers persisted in the sidecar file of a document, and reports a storage failure
	/// separately from an empty sidecar.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the sidecar was read or does not exist as a file;
	/// <see langword="false"/> when the file path is blank or unusable, a folder occupies the sidecar path, or the file
	/// operation failed.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="sidecarExtension"/> does not form a usable file extension.
	/// </exception>
	/// <remarks>
	/// The line numbers are empty when none were stored. A hand-edited sidecar restores
	/// the shape <see cref="Save"/> writes, because <see cref="SidecarLineSerializer"/> parses it tolerantly.
	/// </remarks>
	internal static bool TryRestore(string filePath, string sidecarExtension, out IReadOnlyList<int> lineNumbers, ILogger? logger = null) =>
		TryRestoreWithFileSystem(filePath, sidecarExtension, out lineNumbers, fileSystem: SidecarFileSystem.Default, logger);

	/// <summary>
	/// Restores the persisted line numbers through an injected file-operations implementation, so the failure mapping
	/// can be exercised without a platform-specific file-system failure.
	/// </summary>
	internal static bool TryRestoreWithFileSystem(
		string filePath,
		string sidecarExtension,
		out IReadOnlyList<int> lineNumbers,
		ISidecarFileSystem fileSystem,
		ILogger? logger = null
	)
	{
		ValidateExtension(sidecarExtension);

		logger ??= NullLogger.Instance;

		lineNumbers = [];

		if (string.IsNullOrWhiteSpace(filePath) || Path.EndsInDirectorySeparator(filePath))
			return false;

		string sidecarPath = GetSidecarPath(filePath, sidecarExtension);

		if (!fileSystem.FileExists(sidecarPath))
		{
			if (!fileSystem.DirectoryExists(sidecarPath))
				return true;

			logger.LogWarning("A folder occupies the bookmarks sidecar path {SidecarPath}, so no bookmarks were loaded.", sidecarPath);
			return false;
		}

		try
		{
			// The read materializes the file before the parse, so a failed read never hands a half-read
			// file to the serializer; an unreadable sidecar is reported as a failure with no line
			// numbers.
			lineNumbers = SidecarLineSerializer.Deserialize(fileSystem.ReadAllLines(sidecarPath));
		}
		catch (Exception exception) when (IsRecoverableFileError(exception))
		{
			logger.LogWarning(exception, "The bookmarks sidecar {SidecarPath} could not be read.", sidecarPath);
			return false;
		}

		return true;
	}

	/// <summary>Moves the line numbers of the sidecar of a renamed document to the sidecar of its new path.</summary>
	/// <returns>
	/// <see langword="true"/> when the numbers now sit in the sidecar of the new path and the old sidecar is gone,
	/// or in one of the cases that the remarks list; <see langword="false"/> when a path is blank or unusable,
	/// or a file operation fails.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="sidecarExtension"/> does not form a usable file extension.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The move also returns <see langword="true"/> in these cases:
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The old document had no sidecar, or none with a valid number, and the new path now has no sidecar.
	/// </description>
	/// </item>
	/// <item><description>Both paths name one sidecar.</description></item>
	/// </list>
	/// <para>
	/// On one volume the old sidecar is moved onto the new name in one step that replaces
	/// a sidecar sitting there, so a crash leaves the numbers under one name and never under both, and a failure
	/// leaves both sidecars as they were. Between volumes the numbers are written to the new sidecar before the old
	/// one is deleted, so a failure leaves the old sidecar whole, and a delete that fails after the write
	/// reports <see langword="false"/> with both sidecars in place. A document with nothing stored deletes the sidecar
	/// at the new path.
	/// </para>
	/// </remarks>
	internal static bool Rename(string oldFilePath, string newFilePath, string sidecarExtension, ILogger? logger = null) =>
		RenameWithFileSystem(oldFilePath, newFilePath, sidecarExtension, fileSystem: SidecarFileSystem.Default, logger);

	/// <summary>
	/// Moves the sidecar through an injected file-operations implementation, so the failure mapping can be exercised
	/// without a platform-specific file-system failure.
	/// </summary>
	internal static bool RenameWithFileSystem(
		string oldFilePath,
		string newFilePath,
		string sidecarExtension,
		ISidecarFileSystem fileSystem,
		ILogger? logger = null
	)
	{
		ValidateExtension(sidecarExtension);

		logger ??= NullLogger.Instance;

		if (
			string.IsNullOrWhiteSpace(oldFilePath)
			|| Path.EndsInDirectorySeparator(oldFilePath)
			|| string.IsNullOrWhiteSpace(newFilePath)
			|| Path.EndsInDirectorySeparator(newFilePath)
		)
		{
			return false;
		}

		string oldSidecarPath = GetSidecarPath(oldFilePath, sidecarExtension);
		string newSidecarPath = GetSidecarPath(newFilePath, sidecarExtension);

		try
		{
			// Both paths name one sidecar when only the casing differs on a file system that ignores case, and the delete below would
			// then remove the numbers that the write stored.
			if (LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(Path.GetFullPath(oldSidecarPath), Path.GetFullPath(newSidecarPath)))
				return true;
		}
		catch (Exception exception) when (IsRecoverableFileError(exception))
		{
			logger.LogWarning(exception, "The bookmarks sidecar of {OldFilePath} could not be moved to {NewFilePath}.", oldFilePath, newFilePath);
			return false;
		}

		if (!TryRestoreWithFileSystem(filePath: oldFilePath, sidecarExtension, out IReadOnlyList<int> lineNumbers, fileSystem, logger))
			return false;

		try
		{
			// The old document held nothing, so the new one holds nothing: a sidecar that a deleted document left at the new path must not
			// come back with the renamed one, and an old sidecar with no valid number goes, because the old path holds nothing either.
			if (lineNumbers.Count == 0)
			{
				fileSystem.Delete(newSidecarPath);
				fileSystem.Delete(oldSidecarPath);

				return true;
			}

			// On one volume the move is one atomic step, so a crash leaves the numbers under the old name or the new one and never under both.
			if (fileSystem.SharesVolume(oldSidecarPath, newSidecarPath))
			{
				fileSystem.Move(oldSidecarPath, newSidecarPath);
				return true;
			}
		}
		catch (Exception exception) when (IsRecoverableFileError(exception))
		{
			logger.LogWarning(exception, "The bookmarks sidecar of {OldFilePath} could not be moved to {NewFilePath}.", oldFilePath, newFilePath);
			return false;
		}

		return WriteThenDeleteSidecar(oldSidecarPath, newFilePath, lineNumbers, sidecarExtension, fileSystem, logger);
	}

	// The move between volumes copies and deletes, so the numbers are written to the new sidecar through the atomic writer and the old
	// sidecar is deleted afterwards. A crash between the two steps leaves both sidecars.
	private static bool WriteThenDeleteSidecar(
		string oldSidecarPath,
		string newFilePath,
		IReadOnlyList<int> lineNumbers,
		string sidecarExtension,
		ISidecarFileSystem fileSystem,
		ILogger logger
	)
	{
		if (!SaveWithFileSystem(filePath: newFilePath, lineNumbers, sidecarExtension, fileSystem, logger))
			return false;

		try
		{
			fileSystem.Delete(oldSidecarPath);
			return true;
		}
		catch (Exception exception) when (IsRecoverableFileError(exception))
		{
			logger.LogWarning(exception, "The old bookmarks sidecar {SidecarPath} could not be deleted after its numbers were copied.", oldSidecarPath);
			return false;
		}
	}

	/// <summary>Builds the sidecar path by appending the normalized extension to the document path.</summary>
	/// <exception cref="ArgumentException">
	/// <paramref name="filePath"/> is blank or ends in a directory separator (so it names a folder),
	/// or <paramref name="sidecarExtension"/> does not form a usable file extension.
	/// </exception>
	/// <remarks>
	/// The extension is validated before the path is inspected, so an invalid extension is reported even when the path
	/// is also invalid.
	/// </remarks>
	internal static string GetSidecarPath(string filePath, string sidecarExtension)
	{
		string extension = SidecarFileExtension.Normalize(sidecarExtension);

		if (string.IsNullOrWhiteSpace(filePath))
			throw new ArgumentException("The document path must not be blank.", nameof(filePath));

		if (Path.EndsInDirectorySeparator(filePath))
			throw new ArgumentException("The document path must name a file, not a directory (it ends in a directory separator).", nameof(filePath));

		return filePath + (extension[0] == '.' ? extension : "." + extension);
	}

	/// <summary>Validates a sidecar file extension without building a path.</summary>
	/// <param name="sidecarExtension">The extension to validate, with or without a leading dot.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="sidecarExtension"/> is blank or does not form a usable file extension.
	/// </exception>
	/// <remarks>
	/// Rejects an unusable extension at a configuration boundary, so the failure surfaces when the configuration
	/// is read instead of when a save or restore builds its sidecar path. Validation is platform-independent:
	/// the same extensions are accepted on every operating system.
	/// </remarks>
	internal static void ValidateExtension(string sidecarExtension) => SidecarFileExtension.Normalize(sidecarExtension);
}
