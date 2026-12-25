using System.Globalization;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.FileOperations;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.FileOperations;

/// <summary>
/// A file system for the file operations of a tree list that moves and deletes the files of open documents
/// through the view coordinator.
/// </summary>
/// <remarks>
/// <para>
/// The store changes the file of a document itself, so a move or a delete of a file or of a folder with a document
/// below it goes to the coordinator, which moves or deletes the file and keeps every view in step.
/// </para>
/// <list type="bullet">
/// <item><description>A rename re-keys the documents and their views, and a delete closes them.</description></item>
/// <item>
/// <description>
/// A move that replaces an item carries the documents of the moved item along as a replacing rename.
/// </description>
/// </item>
/// <item>
/// <description>
/// Everything else, such as a file no document tracks and the creation and the copy of a file, is plain work
/// of the inner file system. The coordinator is told of a move among them, so an undo history follows the file.
/// </description>
/// </item>
/// </list>
/// <para>
/// A move is refused, and nothing changes, whatever the moved item is, when a tracked document shows the item
/// it would replace or an item below it.
/// </para>
/// <para>
/// An operation that meets the reload of a document waits a bounded time for it. A move takes the text along that the
/// reload brought, and a delete is refused when the text of a file changed while it waited.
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
	private readonly DocumentFileOperationMessages _messages;

	/// <summary>Creates a file system over the documents of a coordinator.</summary>
	/// <param name="coordinator">The view coordinator whose store holds the documents.</param>
	/// <param name="inner">
	/// The file system that does the plain work, or <see langword="null"/> for the local disk.
	/// </param>
	/// <param name="messages">
	/// The texts of the failures it reports, or <see langword="null"/> for <see cref="DocumentFileOperationMessages.Default"/>.
	/// The inner file system reports its own failures in its own words.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="coordinator"/> is <see langword="null"/>.</exception>
	public DocumentWritableFileTreeFileSystem(
		IDocumentViewCoordinator coordinator,
		IWritableFileTreeFileSystem? inner = null,
		DocumentFileOperationMessages? messages = null
	)
	{
		ArgumentNullException.ThrowIfNull(coordinator);

		_coordinator = coordinator;
		_inner = inner ?? LocalWritableFileTreeFileSystem.Instance;
		_messages = messages ?? DocumentFileOperationMessages.Default;
	}

	/// <inheritdoc/>
	public IReadOnlyList<FileTreeEntry> ReadDirectory(string path) => _inner.ReadDirectory(path);

	/// <inheritdoc/>
	public FileAttributes GetAttributes(string path) => _inner.GetAttributes(path);

	/// <inheritdoc/>
	public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

	/// <inheritdoc/>
	public string GetPathOnDisk(string folderPath, string name) => _inner.GetPathOnDisk(folderPath, name);

	/// <inheritdoc/>
	public string? ReadText(string path) => _inner.ReadText(path);

	/// <inheritdoc/>
	public bool FileExists(string path) => _inner.FileExists(path);

	/// <inheritdoc/>
	public long GetFileLength(string path) => _inner.GetFileLength(path);

	/// <inheritdoc/>
	public DateTime GetLastWriteTimeUtc(string path) => _inner.GetLastWriteTimeUtc(path);

	/// <inheritdoc/>
	public bool HasSameContent(string firstPath, string secondPath) => _inner.HasSameContent(firstPath, secondPath);

	/// <inheritdoc/>
	public IReadOnlyList<string> ReadEntryPaths(string folderPath) => _inner.ReadEntryPaths(folderPath);

	/// <inheritdoc/>
	public string? FindHeldItem(string path) => _inner.FindHeldItem(path);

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
			MoveUntracked(sourcePath, destinationPath, overwrite, isFolder: false);
			return;
		}

		DocumentRenameResult result = WaitFor(
			() =>
			{
				// The file moves with the text that it has by then, so the text that a reload brought meanwhile is not lost.
				DocumentSnapshot current =
					_coordinator.Documents.TryGetSnapshot(snapshot.DocumentUri, out DocumentSnapshot? latest) ? latest : snapshot;

				return _coordinator.RenameAsync(
					new DocumentRenameRequest(Identity: current.Identity, ExpectedOnDiskStamp: current.OnDiskStamp, destinationPath)
					{
						Overwrite = overwrite,
					}
				);
			},

			result => result.StoreResult.Outcome == DocumentRenameOutcome.OperationInProgress
		).StoreResult;

		if (result.Outcome is not (DocumentRenameOutcome.Renamed or DocumentRenameOutcome.Unchanged))
			throw new IOException(DescribeFailure(_messages.MoveFailedFormat, sourcePath, result.Outcome, result.Failure));
	}

	// The inner file system would replace the item at the destination under a document that shows it. The store refuses that for a moved document, so
	// the plain move refuses it too. The coordinator knows nothing of the move, so it is told, and the undo histories follow the item.
	private void MoveUntracked(string sourcePath, string destinationPath, bool overwrite, bool isFolder)
	{
		if (
			overwrite
			&& (
				_coordinator.Documents.TryGetSnapshot(DocumentUri.FromLocalPath(destinationPath), out _)
				|| _coordinator.Documents.GetSnapshotsUnderFolder(destinationPath).Count > 0
			)
		)
		{
			throw new IOException(
				string.Format(CultureInfo.CurrentCulture, _messages.MoveReplacesDocumentFormat, Path.GetFileName(sourcePath), Path.GetFileName(destinationPath))
			);
		}

		_inner.Move(sourcePath, destinationPath, overwrite);
		_coordinator.ReportMove(sourcePath, destinationPath, isFolder);
	}

	private void MoveFolder(string sourcePath, string destinationPath, bool overwrite)
	{
		if (_coordinator.Documents.GetSnapshotsUnderFolder(sourcePath).Count == 0)
		{
			MoveUntracked(sourcePath, destinationPath, overwrite, isFolder: true);
			return;
		}

		DocumentFolderRenameResult? result =
			WaitFor(
				() => _coordinator.RenameFolderAsync(new DocumentFolderRenameRequest(sourcePath, destinationPath) { Overwrite = overwrite }),
				result => result.StoreResult is { Outcome: DocumentFolderRenameOutcome.OperationInProgress }
			).StoreResult
			?? throw new IOException(string.Format(CultureInfo.CurrentCulture, _messages.MoveLeaseFormat, Path.GetFileName(sourcePath)));

		if (result.Outcome is not (DocumentFolderRenameOutcome.Renamed or DocumentFolderRenameOutcome.Unchanged))
			throw new IOException(DescribeFailure(_messages.MoveFailedFormat, sourcePath, result.Outcome, result.Failure));
	}

	private void DeleteFile(string path, bool onlyIfEmpty)
	{
		if (!_coordinator.Documents.TryGetSnapshot(DocumentUri.FromLocalPath(path), out DocumentSnapshot? snapshot))
		{
			_inner.Delete(path, onlyIfEmpty);
			return;
		}

		DocumentDeleteResult? result =
			WaitFor(
				() =>
				{
					if (onlyIfEmpty && _inner.GetFileLength(path) > 0)
						throw new IOException(string.Format(CultureInfo.CurrentCulture, _messages.FileNotEmptyFormat, path));

					return _coordinator.DeleteAsync(new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp));
				},

				result => result.StoreResult is { Outcome: DocumentDeleteOutcome.OperationInProgress }
			).StoreResult
			?? throw new IOException(string.Format(CultureInfo.CurrentCulture, _messages.DeleteUnpublishedFormat, Path.GetFileName(path)));

		if (result.Outcome is DocumentDeleteOutcome.StaleVersion or DocumentDeleteOutcome.ExternalFileConflict)
			throw ChangedMeanwhile(path);

		if (result.Outcome != DocumentDeleteOutcome.Deleted)
			throw new IOException(DescribeFailure(_messages.DeleteFailedFormat, path, result.Outcome, result.Failure));
	}

	private void DeleteFolder(string path, bool onlyIfEmpty)
	{
		IReadOnlyList<DocumentSnapshot> documents = _coordinator.Documents.GetSnapshotsUnderFolder(path);

		// A folder that holds nothing holds no document, and a folder with no document below it needs no coordinator.
		if (onlyIfEmpty || documents.Count == 0)
		{
			_inner.Delete(path, onlyIfEmpty);
			return;
		}

		HashSet<(string Path, long Length, DateTime WriteTime)> content = ReadContent(path);

		// The store knows the versions of its documents and nothing of the other files, which the delete takes too.
		DocumentFolderDeleteRequest request = new(path)
		{
			ExpectedDocuments = [.. documents.Select(document => document.Identity)],
			CheckPreconditionAsync = _ => Task.FromResult(ReadContent(path).SetEquals(content)),
		};

		DocumentFolderDeleteResult? result =
			WaitFor(
				() => _coordinator.DeleteFolderAsync(request),
				result => result.StoreResult is { Outcome: DocumentFolderDeleteOutcome.OperationInProgress }
			).StoreResult
			?? throw new IOException(string.Format(CultureInfo.CurrentCulture, _messages.DeleteFolderUnpublishedFormat, Path.GetFileName(path)));

		if (result.Outcome is DocumentFolderDeleteOutcome.StaleVersion or DocumentFolderDeleteOutcome.ExternalFileConflict)
			throw ChangedMeanwhile(path);

		if (!result.Succeeded)
			throw new IOException(DescribeFailure(_messages.DeleteFailedFormat, path, result.Outcome, result.Failure));
	}

	// The runner calls on a pool thread, so waiting here never blocks the dispatcher that the coordinator reaches the views through. The reload of
	// a file watcher can hold a document at the moment of the call, so the call waits a bounded time for it.
	private static TResult WaitFor<TResult>(Func<Task<TResult>> operation, Func<TResult, bool> isInProgress) =>
		DocumentOperationRetry.WhileInProgressAsync(_ => operation(), isInProgress).GetAwaiter().GetResult();

	// Reads each file below a folder with its length and write time, and each folder, so a delete can tell that one was added or written.
	private HashSet<(string Path, long Length, DateTime WriteTime)> ReadContent(string folderPath)
	{
		HashSet<(string Path, long Length, DateTime WriteTime)> content = [];
		Stack<string> folders = new([folderPath]);

		while (folders.TryPop(out string? folder))
		{
			foreach (FileTreeEntry entry in _inner.ReadDirectory(folder))
			{
				if (entry.IsDirectory)
				{
					_ = content.Add((entry.FilePath, Length: 0, WriteTime: default));
					folders.Push(entry.FilePath);
				}
				else
				{
					_ = content.Add((entry.FilePath, _inner.GetFileLength(entry.FilePath), _inner.GetLastWriteTimeUtc(entry.FilePath)));
				}
			}
		}

		return content;
	}

	private IOException ChangedMeanwhile(string path) =>
		new(string.Format(CultureInfo.CurrentCulture, _messages.DeleteChangedFormat, Path.GetFileName(path)));

	private string DescribeFailure(string format, string path, Enum outcome, DocumentOperationFailure? failure)
	{
		string reason = failure?.Message ?? string.Format(CultureInfo.CurrentCulture, _messages.NoReasonFormat, outcome);

		return string.Format(CultureInfo.CurrentCulture, format, Path.GetFileName(path), reason);
	}
}
