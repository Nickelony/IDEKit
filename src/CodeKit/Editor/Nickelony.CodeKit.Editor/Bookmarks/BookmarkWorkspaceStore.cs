using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.WorkspaceState;

namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>
/// Persists bookmarked line numbers in one state file of a workspace, for every document the workspace holds.
/// </summary>
/// <remarks>
/// The store keeps the bookmarks of all documents in the file <c>bookmarks.json</c> of the state
/// folder of a <see cref="WorkspaceStateStore"/>, so a project folder gains no file per document. A document is keyed
/// by the path of its file: a document below the root folder of the workspace is stored under its path from the root,
/// so a workspace that is copied or moved keeps its bookmarks, and a document elsewhere is stored under its full path.
/// A document that is no <c>file</c> URI has no key, so every member reports <see langword="false"/> for it. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorNavigationGuide.md#bookmarks">editor navigation guide</see>
/// owns the contract the bundled stores share. Use <see cref="BookmarkSidecarStore"/> for a host that has no workspace.
/// A save, a load or a rename that fails reports <see langword="false"/> and logs the outcome and the exception to the
/// logger the host gives the constructor, because the interface carries no reason. The asynchronous members await the
/// state file instead of blocking on it, and <see cref="TryRenameFolder"/> and <see cref="TryRemoveFolder"/> move or
/// remove the entries below a folder in one update of the file.
/// </remarks>
public sealed class BookmarkWorkspaceStore : IBookmarkStore
{
	/// <summary>The name of the state file that holds the bookmarks of the workspace.</summary>
	internal const string FileName = "bookmarks.json";

	private static readonly JsonTypeInfo<BookmarkStateFile> s_typeInfo = BookmarkStateSerialization.Default.BookmarkStateFile;

	private readonly WorkspaceStateStore _workspaceState;
	private readonly StringComparer _keyComparer;
	private readonly ILogger _logger;

	private int _publishCount;

	/// <param name="workspaceState">The state of the workspace whose documents the store keeps bookmarks for.</param>
	/// <param name="logger">
	/// The logger that receives a warning with the exception for each failed operation, or <see langword="null"/> to
	/// log nothing.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="workspaceState"/> is <see langword="null"/>.</exception>
	public BookmarkWorkspaceStore(WorkspaceStateStore workspaceState, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(workspaceState);

		_workspaceState = workspaceState;
		_keyComparer = workspaceState.PathComparison.Comparer;
		_logger = logger ?? NullLogger.Instance;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A document that is no <c>file</c> URI reports <see langword="false"/>. Entries below one are ignored
	/// while at least one valid entry remains; a set whose entries are all below one is rejected as a caller bug,
	/// so the stored numbers stay untouched instead of being removed. An empty set removes the entry of the document
	/// and creates no file when none exists.
	/// </remarks>
	public bool TrySave(DocumentUri documentUri, IReadOnlyList<int> bookmarkLineNumbers)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(bookmarkLineNumbers);

		// The store contract is synchronous. The state store awaits with ConfigureAwait(false) throughout, so blocking on it from a thread that
		// owns a synchronization context cannot deadlock.
		return SaveAsync(documentUri, bookmarkLineNumbers, CancellationToken.None).GetAwaiter().GetResult();
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The state file is read and written with asynchronous I/O that does not capture the context of the caller, so no
	/// thread waits for the disk. A canceled token cancels the read or the write that is pending: the task ends
	/// canceled, and awaiting it throws <see cref="OperationCanceledException"/>. A write that began is not undone.
	/// </remarks>
	public Task<bool> TrySaveAsync(DocumentUri documentUri, IReadOnlyList<int> bookmarkLineNumbers, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(bookmarkLineNumbers);

		return SaveAsync(documentUri, bookmarkLineNumbers, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A document with no stored entry loads as an empty list, so a missing file, an empty set and a document
	/// that was never saved read alike.
	/// </remarks>
	public bool TryLoad(DocumentUri documentUri, out IReadOnlyList<int> bookmarkLineNumbers)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		// The store contract is synchronous. The state store awaits with ConfigureAwait(false) throughout, so blocking on it from a thread that
		// owns a synchronization context cannot deadlock.
		BookmarkLoadResult result = ReadAsync(documentUri, CancellationToken.None).GetAwaiter().GetResult();

		bookmarkLineNumbers = result.LineNumbers;

		return result.Succeeded;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The state file is read with asynchronous I/O that does not capture the context of the caller. A canceled token
	/// cancels the read: the task ends canceled, and awaiting it throws <see cref="OperationCanceledException"/>.
	/// </remarks>
	public Task<BookmarkLoadResult> LoadAsync(DocumentUri documentUri, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		return ReadAsync(documentUri, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The entry of the old document is stored under the key of the new one and removed from the old key in one publish
	/// of the file, so a failure leaves the entry where it was. A document with no entry removes the entry
	/// of the new key, because the new key holds exactly what the old one held. A document that is no <c>file</c> URI
	/// reports <see langword="false"/>.
	/// </remarks>
	public bool TryRename(DocumentUri oldDocumentUri, DocumentUri newDocumentUri)
	{
		ArgumentNullException.ThrowIfNull(oldDocumentUri);
		ArgumentNullException.ThrowIfNull(newDocumentUri);

		// The store contract is synchronous. The state store awaits with ConfigureAwait(false) throughout, so blocking on it from a thread that
		// owns a synchronization context cannot deadlock.
		return RenameAsync(oldDocumentUri, newDocumentUri, CancellationToken.None).GetAwaiter().GetResult();
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The same as <see cref="TrySave"/> with an empty set, so the entry of the document goes, and a document with no entry creates no file.
	/// </remarks>
	public bool TryRemove(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		return TrySave(documentUri, []);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The state file is read and written with asynchronous I/O that does not capture the context of the caller. A canceled
	/// token cancels the read or the write that is pending: the task ends canceled, and awaiting it throws
	/// <see cref="OperationCanceledException"/>.
	/// </remarks>
	public Task<bool> TryRenameAsync(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(oldDocumentUri);
		ArgumentNullException.ThrowIfNull(newDocumentUri);

		return RenameAsync(oldDocumentUri, newDocumentUri, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Every entry whose document lies below the old folder, by the case rule of the workspace, is stored under the key of
	/// the same relative path below the new folder, and removed from its old key, in one publish of the file: one read and one
	/// write for the whole folder. An entry that the new folder already held for a moved path is replaced. A folder
	/// that is no <c>file</c> URI reports <see langword="false"/>, and a folder with no entry changes nothing and reports
	/// <see langword="true"/>.
	/// </remarks>
	public bool TryRenameFolder(DocumentUri oldFolderUri, DocumentUri newFolderUri)
	{
		ArgumentNullException.ThrowIfNull(oldFolderUri);
		ArgumentNullException.ThrowIfNull(newFolderUri);

		if (oldFolderUri.LocalPath is not { } oldFolder || newFolderUri.LocalPath is not { } newFolder)
			return false;

		if (_keyComparer.Equals(oldFolder, newFolder))
			return true;

		// The store contract is synchronous. The state store awaits with ConfigureAwait(false) throughout, so blocking on it from a thread that
		// owns a synchronization context cannot deadlock.
		return UpdateAsync(entries => MoveFolder(entries, oldFolder, newFolder), CancellationToken.None).GetAwaiter().GetResult();
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Every entry whose document lies below the folder, by the case rule of the workspace, is removed in one publish of
	/// the file. A folder that is no <c>file</c> URI reports <see langword="false"/>, and a folder with no entry creates no
	/// file and reports <see langword="true"/>.
	/// </remarks>
	public bool TryRemoveFolder(DocumentUri folderUri)
	{
		ArgumentNullException.ThrowIfNull(folderUri);

		if (folderUri.LocalPath is not { } folder)
			return false;

		// The store contract is synchronous. The state store awaits with ConfigureAwait(false) throughout, so blocking on it from a thread that
		// owns a synchronization context cannot deadlock.
		return UpdateAsync(entries => RemoveFolder(entries, folder), CancellationToken.None).GetAwaiter().GetResult();
	}

	// The number of changes that were handed to the state file to publish; a test counts it to tell one update from a loop of updates.
	internal int PublishCount => Volatile.Read(ref _publishCount);

	private Task<bool> SaveAsync(DocumentUri documentUri, IReadOnlyList<int> bookmarkLineNumbers, CancellationToken cancellationToken)
	{
		if (!TryGetKey(documentUri, out string key) || BookmarkLineNormalizer.Normalize(bookmarkLineNumbers) is not { } lineNumbers)
			return Task.FromResult(false);

		return UpdateAsync(
			entries =>
			{
				bool stored = entries.TryGetValue(key, out int[]? current);

				if (lineNumbers.Length == 0)
					return stored && entries.Remove(key);

				if (stored && current is not null && current.AsSpan().SequenceEqual(lineNumbers))
					return false;

				entries[key] = lineNumbers;
				return true;
			},
			cancellationToken
		);
	}

	private async Task<BookmarkLoadResult> ReadAsync(DocumentUri documentUri, CancellationToken cancellationToken)
	{
		if (!TryGetKey(documentUri, out string key))
			return new BookmarkLoadResult(Succeeded: false, LineNumbers: []);

		WorkspaceStateReadResult<BookmarkStateFile> read = await _workspaceState.ReadAsync(FileName, s_typeInfo, cancellationToken).ConfigureAwait(false);

		switch (read.Outcome)
		{
			case WorkspaceStateReadOutcome.Missing:
				return new BookmarkLoadResult(Succeeded: true, LineNumbers: []);

			case WorkspaceStateReadOutcome.Read when read.Value is { Version: BookmarkStateFile.CurrentVersion } state:
				IReadOnlyList<int> lineNumbers = [];

				if (BookmarkStateFile.CopyEntries(state, _keyComparer).TryGetValue(key, out int[]? stored))
					lineNumbers = BookmarkLineNormalizer.Normalize(stored) ?? [];

				return new BookmarkLoadResult(Succeeded: true, lineNumbers);

			case WorkspaceStateReadOutcome.Canceled:
				throw new OperationCanceledException(cancellationToken);

			case WorkspaceStateReadOutcome.Read:
				_logger.LogWarning("The bookmarks state file {FileName} has an unsupported version, so no bookmarks were loaded.", FileName);
				return new BookmarkLoadResult(Succeeded: false, LineNumbers: []);

			default:
				_logger.LogWarning(read.Exception, "The bookmarks state file {FileName} could not be read: {Outcome}.", FileName, read.Outcome);
				return new BookmarkLoadResult(Succeeded: false, LineNumbers: []);
		}
	}

	private Task<bool> RenameAsync(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, CancellationToken cancellationToken)
	{
		if (!TryGetKey(oldDocumentUri, out string oldKey) || !TryGetKey(newDocumentUri, out string newKey))
			return Task.FromResult(false);

		if (_keyComparer.Equals(oldKey, newKey))
			return Task.FromResult(true);

		return UpdateAsync(
			entries =>
			{
				if (!entries.Remove(oldKey, out int[]? moved))
					return entries.Remove(newKey);

				entries[newKey] = moved;
				return true;
			},
			cancellationToken
		);
	}

	// Moves the entry of each document below the old folder to the same relative path below the new one, and reports whether any entry moved.
	private bool MoveFolder(Dictionary<string, int[]> entries, string oldFolder, string newFolder)
	{
		List<(string OldKey, string NewKey, int[] LineNumbers)> moves = [];

		foreach ((string key, int[] lineNumbers) in entries)
		{
			if (
				TryGetRelativePath(key, oldFolder, out string relativePath)
				&& _workspaceState.TryGetKey(Path.Combine(newFolder, relativePath), out string newKey)
			)
			{
				moves.Add((key, newKey, lineNumbers));
			}
		}

		foreach ((string oldKey, _, _) in moves)
			entries.Remove(oldKey);

		foreach ((_, string newKey, int[] lineNumbers) in moves)
			entries[newKey] = lineNumbers;

		return moves.Count > 0;
	}

	// Removes the entry of each document below the folder, and reports whether any entry went.
	private bool RemoveFolder(Dictionary<string, int[]> entries, string folder)
	{
		string[] gone = [.. entries.Keys.Where(key => TryGetRelativePath(key, folder, out _))];

		foreach (string key in gone)
			entries.Remove(key);

		return gone.Length > 0;
	}

	// A key belongs to the folder when its document lies below it; the folder itself is no document.
	private bool TryGetRelativePath(string key, string folder, out string relativePath)
	{
		relativePath = string.Empty;

		return _workspaceState.TryGetFilePath(key, out string filePath)
			&& LocalPath.TryGetRelativePath(filePath, folder, _workspaceState.PathComparison, out relativePath)
			&& relativePath.Length > 0;
	}

	private bool TryGetKey(DocumentUri documentUri, out string key)
	{
		key = string.Empty;
		return documentUri.LocalPath is { } filePath && _workspaceState.TryGetKey(filePath, out key);
	}

	// Applies a change to the entries of the file and publishes the result; the change returns false to leave the file as it is. A file that
	// does not parse or that has another version is never changed, and the call reports false.
	private async Task<bool> UpdateAsync(Func<Dictionary<string, int[]>, bool> change, CancellationToken cancellationToken)
	{
		bool unsupported = false;

		WorkspaceStateWriteResult result = await _workspaceState
			.UpdateAsync(
				FileName,
				s_typeInfo,

				state =>
				{
					if (state is { Version: not BookmarkStateFile.CurrentVersion })
					{
						unsupported = true;
						return null;
					}

					Dictionary<string, int[]> entries = BookmarkStateFile.CopyEntries(state, _keyComparer);

					if (!change(entries))
						return null;

					Interlocked.Increment(ref _publishCount);

					return BookmarkStateFile.FromEntries(entries, state);
				},

				cancellationToken
			)
			.ConfigureAwait(false);

		if (unsupported)
		{
			_logger.LogWarning("The bookmarks state file {FileName} has an unsupported version, so it was left as it is.", FileName);
			return false;
		}

		if (result.Outcome is WorkspaceStateWriteOutcome.Written or WorkspaceStateWriteOutcome.Unchanged)
			return true;

		if (result.Outcome == WorkspaceStateWriteOutcome.Canceled)
			throw new OperationCanceledException(cancellationToken);

		_logger.LogWarning(result.Exception, "The bookmarks state file {FileName} was not written: {Outcome}.", FileName, result.Outcome);

		return false;
	}
}
