using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.FileOperations;

namespace Nickelony.CodeKit.Documents.Views.FileOperations;

/// <summary>
/// A file system for the file operations of a tree list that moves and deletes the files of open documents
/// through the view coordinator, so a rename re-keys the documents and their views, and a delete closes them.
/// </summary>
/// <remarks>
/// <para>
/// The store changes the file of a document itself, so a move or a delete of a file or of a folder
/// with a document below it goes to the coordinator, which moves or deletes the file and keeps every view in step.
/// A move that replaces an item carries the documents of the moved item along as a replacing rename.
/// Whatever the moved item is, the move is refused, and nothing changes, when a tracked document shows
/// the item it would replace or an item below it. Everything else, such as a file no document tracks and the creation
/// and the copy of a file, is plain work of the inner file system.
/// </para>
/// <para>
/// The members run on a pool thread, as the runner of the file operations calls them, so one waits for the coordinator
/// while the coordinator reaches the views through its dispatcher. A call from the UI thread would wait on itself.
/// </para>
/// </remarks>
public sealed class DocumentWritableFileTreeFileSystem : IWritableFileTreeFileSystem
{
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly IWritableFileTreeFileSystem _inner;

	/// <summary>Creates a file system over the documents of a coordinator.</summary>
	/// <param name="coordinator">The view coordinator whose store holds the documents.</param>
	/// <param name="inner">
	/// The file system that does the plain work, or <see langword="null"/> for the local disk.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="coordinator"/> is <see langword="null"/>.</exception>
	public DocumentWritableFileTreeFileSystem(IDocumentViewCoordinator coordinator, IWritableFileTreeFileSystem? inner = null)
	{
		ArgumentNullException.ThrowIfNull(coordinator);

		_coordinator = coordinator;
		_inner = inner ?? LocalWritableFileTreeFileSystem.Instance;
	}

	/// <inheritdoc/>
	public IReadOnlyList<FileTreeEntry> ReadFolder(string folderPath) => _inner.ReadFolder(folderPath);

	/// <inheritdoc/>
	public FileAttributes GetAttributes(string path) => _inner.GetAttributes(path);

	/// <inheritdoc/>
	public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

	/// <inheritdoc/>
	public string GetPathOnDisk(string folderPath, string name) => _inner.GetPathOnDisk(folderPath, name);

	/// <inheritdoc/>
	public string? ReadText(string filePath) => _inner.ReadText(filePath);

	/// <inheritdoc/>
	public bool FileExists(string path) => _inner.FileExists(path);

	/// <inheritdoc/>
	public long GetFileLength(string path) => _inner.GetFileLength(path);

	/// <inheritdoc/>
	public DateTime GetLastWriteTimeUtc(string path) => _inner.GetLastWriteTimeUtc(path);

	/// <inheritdoc/>
	public void CreateDirectory(string path) => _inner.CreateDirectory(path);

	/// <inheritdoc/>
	public void CreateFile(string path) => _inner.CreateFile(path);

	/// <inheritdoc/>
	public void Copy(string sourcePath, string destinationPath, bool overwrite) => _inner.Copy(sourcePath, destinationPath, overwrite);

	/// <inheritdoc/>
	/// <exception cref="IOException">The store or a view refused the move of a document.</exception>
	public void Move(string sourcePath, string destinationPath, bool overwrite)
	{
		ArgumentNullException.ThrowIfNull(sourcePath);
		ArgumentNullException.ThrowIfNull(destinationPath);

		if (_inner.DirectoryExists(sourcePath))
			MoveFolder(sourcePath, destinationPath, overwrite);
		else
			MoveFile(sourcePath, destinationPath, overwrite);
	}

	/// <inheritdoc/>
	/// <exception cref="IOException">
	/// The store or a view refused the delete of a document, or <paramref name="onlyIfEmpty"/> is set and the item
	/// is not empty.
	/// </exception>
	public void Delete(string path, bool onlyIfEmpty)
	{
		ArgumentNullException.ThrowIfNull(path);

		if (_inner.DirectoryExists(path))
			DeleteFolder(path, onlyIfEmpty);
		else
			DeleteFile(path, onlyIfEmpty);
	}

	private void MoveFile(string sourcePath, string destinationPath, bool overwrite)
	{
		if (!_coordinator.Documents.TryGetSnapshot(DocumentUri.FromLocalPath(sourcePath), out DocumentSnapshot? snapshot))
		{
			ThrowWhenItReplacesADocument(sourcePath, destinationPath, overwrite);
			_inner.Move(sourcePath, destinationPath, overwrite);

			return;
		}

		// The runner calls on a pool thread, so waiting here never blocks the dispatcher that the coordinator reaches the views through.
		DocumentRenameResult result = _coordinator
			.RenameAsync(new DocumentRenameRequest(Identity: snapshot.Identity, ExpectedOnDiskStamp: snapshot.OnDiskStamp, destinationPath, ReplaceExisting: overwrite))
			.GetAwaiter()
			.GetResult()
			.StoreResult;

		if (result.Outcome is not (DocumentRenameOutcome.Renamed or DocumentRenameOutcome.NoChange))
			throw new IOException($"\"{Path.GetFileName(sourcePath)}\" was not moved: {result.Failure?.Message ?? result.Outcome.ToString()}.");
	}

	// An item that no document tracks is moved by the inner file system, which would replace the item at the destination under a
	// document that shows it. The store refuses that for a moved document, so the plain move refuses it too.
	private void ThrowWhenItReplacesADocument(string sourcePath, string destinationPath, bool overwrite)
	{
		if (
			overwrite
			&& (
				_coordinator.Documents.TryGetSnapshot(DocumentUri.FromLocalPath(destinationPath), out _)
				|| _coordinator.Documents.GetSnapshotsUnderDirectory(destinationPath).Count > 0
			)
		)
		{
			throw new IOException(
				$"\"{Path.GetFileName(sourcePath)}\" was not moved: a document shows \"{Path.GetFileName(destinationPath)}\" or an item below it, which the move would replace."
			);
		}
	}

	private void MoveFolder(string sourcePath, string destinationPath, bool overwrite)
	{
		if (_coordinator.Documents.GetSnapshotsUnderDirectory(sourcePath).Count == 0)
		{
			ThrowWhenItReplacesADocument(sourcePath, destinationPath, overwrite);
			_inner.Move(sourcePath, destinationPath, overwrite);

			return;
		}

		DocumentDirectoryRenameResult? result =
			_coordinator
				.RenameDirectoryAsync(new DocumentDirectoryRenameRequest(sourcePath, destinationPath, ReplaceExisting: overwrite))
				.GetAwaiter()
				.GetResult()
				.StoreResult
			?? throw new IOException($"\"{Path.GetFileName(sourcePath)}\" was not moved: a view below it could not enter its lease for the move.");

		if (result.Outcome is not (DocumentDirectoryRenameOutcome.Renamed or DocumentDirectoryRenameOutcome.NoChange))
			throw new IOException($"\"{Path.GetFileName(sourcePath)}\" was not moved: {result.Failure?.Message ?? result.Outcome.ToString()}.");
	}

	private void DeleteFile(string path, bool onlyIfEmpty)
	{
		if (onlyIfEmpty && _inner.GetFileLength(path) > 0)
			throw new IOException($"The file \"{path}\" is not empty.");

		if (!_coordinator.Documents.TryGetSnapshot(DocumentUri.FromLocalPath(path), out DocumentSnapshot? snapshot))
		{
			_inner.Delete(path, onlyIfEmpty);
			return;
		}

		DocumentDeleteResult? result =
			_coordinator.DeleteAsync(new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp)).GetAwaiter().GetResult().StoreResult
			?? throw new IOException($"\"{Path.GetFileName(path)}\" was not deleted: a view of it holds edits that it has not published.");

		if (result.Outcome != DocumentDeleteOutcome.Deleted)
			throw new IOException($"\"{Path.GetFileName(path)}\" was not deleted: {result.Failure?.Message ?? result.Outcome.ToString()}.");
	}

	private void DeleteFolder(string path, bool onlyIfEmpty)
	{
		// A folder that holds nothing holds no document, and a folder with no document below it needs no coordinator.
		if (onlyIfEmpty || _coordinator.Documents.GetSnapshotsUnderDirectory(path).Count == 0)
		{
			_inner.Delete(path, onlyIfEmpty);
			return;
		}

		DocumentDirectoryDeleteResult? result =
			_coordinator.DeleteDirectoryAsync(new DocumentDirectoryDeleteRequest(path)).GetAwaiter().GetResult().StoreResult
			?? throw new IOException($"\"{Path.GetFileName(path)}\" was not deleted: a view below it holds edits that it has not published.");

		if (result.Outcome != DocumentDirectoryDeleteOutcome.Deleted)
			throw new IOException($"\"{Path.GetFileName(path)}\" was not deleted: {result.Failure?.Message ?? result.Outcome.ToString()}.");
	}
}
