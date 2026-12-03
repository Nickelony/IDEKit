using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// Moves a deleted file or folder into a trash folder instead of erasing it, as an editor that sends deletions
/// to a recycle bin does.
/// </summary>
/// <param name="inner">The file system that reads, writes and moves.</param>
/// <param name="trashFolderPath">The folder that receives one subfolder per deletion.</param>
/// <remarks>
/// The trash lives beside the sample folder, so the explorer and the language servers never see it. A file that changed
/// since the store read it is not moved, which the stamp check of the inner file system reports as a conflict.
/// The place of each item stays known until <see cref="TryTakeTrashedPath"/> takes it, so the explorer can put
/// the item back.
/// </remarks>
internal sealed class TrashDocumentFileSystem(IDocumentFileSystem inner, string trashFolderPath) : DocumentFileSystemDecorator(inner)
{
	private readonly ConcurrentDictionary<string, string> _trashed = new(SampleDocuments.PathComparer);

	/// <summary>The folder that receives the deleted files and folders.</summary>
	internal string TrashFolderPath { get; } = trashFolderPath;

	/// <summary>Takes the place in the trash of the item that a delete moved from a path.</summary>
	/// <param name="path">The path the item was deleted from.</param>
	/// <param name="trashedPath">
	/// The path of the item in the trash when the call returns <see langword="true"/>.
	/// </param>
	/// <returns>
	/// <see langword="false"/> when no delete of the path is on record, or its place was taken already.
	/// </returns>
	internal bool TryTakeTrashedPath(string path, [NotNullWhen(true)] out string? trashedPath) =>
		_trashed.TryRemove(LocalPath.Normalize(path), out trashedPath);

	public override async Task<FileDeleteResult> DeleteAsync(string path, FileStamp expectedStamp, CancellationToken cancellationToken = default)
	{
		FileStamp actual = await Inner.CaptureStampAsync(path, cancellationToken).ConfigureAwait(false);

		if (actual != expectedStamp)
			return new FileDeleteResult(FileDeleteOutcome.ExternalFileConflict, actual);

		string trashPath = NextTrashPath(path);

		FileMoveResult moved = await Inner
			.MoveAsync(
				sourcePath: path,
				destinationPath: trashPath,
				expectedSourceStamp: expectedStamp,
				identityPolicy: SampleDocuments.IdentityPolicy,
				cancellationToken
			)
			.ConfigureAwait(false);

		return RecordTrashed(moved, path, trashPath);
	}

	public override async Task<FileDeleteResult> DeleteDirectoryAsync(string path, CancellationToken cancellationToken = default)
	{
		string trashPath = NextTrashPath(path);

		FileMoveResult moved = await Inner
			.MoveDirectoryAsync(sourcePath: path, destinationPath: trashPath, identityPolicy: SampleDocuments.IdentityPolicy, cancellationToken)
			.ConfigureAwait(false);

		return RecordTrashed(moved, path, trashPath);
	}

	private FileDeleteResult RecordTrashed(FileMoveResult moved, string path, string trashPath)
	{
		if (moved.Outcome != FileMoveOutcome.Moved)
			return new FileDeleteResult(FileDeleteOutcome.DeleteFailed, Failure: moved.Failure);

		_trashed[LocalPath.Normalize(path)] = trashPath;
		return new FileDeleteResult(FileDeleteOutcome.Deleted);
	}

	// Each deletion gets a folder of its own, so a file deleted twice keeps both copies.
	private string NextTrashPath(string path)
	{
		string folder = Path.Combine(TrashFolderPath, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}");
		Directory.CreateDirectory(folder);

		return Path.Combine(folder, Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
	}
}
