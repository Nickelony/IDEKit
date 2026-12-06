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
/// logger the host gives the constructor, because the interface carries no reason.
/// </remarks>
public sealed class BookmarkWorkspaceStore : IBookmarkStore
{
	/// <summary>The name of the state file that holds the bookmarks of the workspace.</summary>
	internal const string FileName = "bookmarks.json";

	private static readonly JsonTypeInfo<BookmarkStateFile> s_typeInfo = BookmarkStateSerialization.Default.BookmarkStateFile;

	private readonly WorkspaceStateStore _workspaceState;
	private readonly StringComparer _keyComparer;
	private readonly ILogger _logger;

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

		if (!TryGetKey(documentUri, out string key) || BookmarkLineNormalizer.Normalize(bookmarkLineNumbers) is not { } lineNumbers)
			return false;

		return Update(entries =>
		{
			bool stored = entries.TryGetValue(key, out int[]? current);

			if (lineNumbers.Length == 0)
				return stored && entries.Remove(key);

			if (stored && current is not null && current.AsSpan().SequenceEqual(lineNumbers))
				return false;

			entries[key] = lineNumbers;
			return true;
		});
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A document with no stored entry loads as an empty list, so a missing file, an empty set and a document
	/// that was never saved read alike.
	/// </remarks>
	public bool TryLoad(DocumentUri documentUri, out IReadOnlyList<int> bookmarkLineNumbers)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		bookmarkLineNumbers = [];

		if (!TryGetKey(documentUri, out string key))
			return false;

		// The store contract is synchronous. The state store awaits with ConfigureAwait(false) throughout, so blocking on it from a thread that
		// owns a synchronization context cannot deadlock.
		WorkspaceStateReadResult<BookmarkStateFile> read = _workspaceState.ReadAsync(FileName, s_typeInfo).GetAwaiter().GetResult();

		switch (read.Outcome)
		{
			case WorkspaceStateReadOutcome.Missing:
				return true;

			case WorkspaceStateReadOutcome.Read when read.Value is { Version: BookmarkStateFile.CurrentVersion } state:
				if (BookmarkStateFile.CopyEntries(state, _keyComparer).TryGetValue(key, out int[]? stored))
					bookmarkLineNumbers = BookmarkLineNormalizer.Normalize(stored) ?? [];

				return true;

			case WorkspaceStateReadOutcome.Read:
				_logger.LogWarning("The bookmarks state file {FileName} has an unsupported version, so no bookmarks were loaded.", FileName);
				return false;

			default:
				_logger.LogWarning(read.Exception, "The bookmarks state file {FileName} could not be read: {Outcome}.", FileName, read.Outcome);
				return false;
		}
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

		if (!TryGetKey(oldDocumentUri, out string oldKey) || !TryGetKey(newDocumentUri, out string newKey))
			return false;

		if (_keyComparer.Equals(oldKey, newKey))
			return true;

		return Update(entries =>
		{
			if (!entries.Remove(oldKey, out int[]? moved))
				return entries.Remove(newKey);

			entries[newKey] = moved;
			return true;
		});
	}

	private bool TryGetKey(DocumentUri documentUri, out string key)
	{
		key = string.Empty;
		return documentUri.LocalPath is { } filePath && _workspaceState.TryGetKey(filePath, out key);
	}

	// Applies a change to the entries of the file and publishes the result; the change returns false to leave the file as it is. A file that
	// does not parse or that has another version is never changed, and the call reports false.
	private bool Update(Func<Dictionary<string, int[]>, bool> change)
	{
		bool unsupported = false;

		// The store contract is synchronous. The state store awaits with ConfigureAwait(false) throughout, so blocking on it from a thread that
		// owns a synchronization context cannot deadlock.
		WorkspaceStateWriteResult result = _workspaceState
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

					return change(entries) ? BookmarkStateFile.FromEntries(entries, state) : null;
				}
			)
			.GetAwaiter()
			.GetResult();

		if (unsupported)
		{
			_logger.LogWarning("The bookmarks state file {FileName} has an unsupported version, so it was left as it is.", FileName);
			return false;
		}

		if (result.Outcome is WorkspaceStateWriteOutcome.Written or WorkspaceStateWriteOutcome.Unchanged)
			return true;

		_logger.LogWarning(result.Exception, "The bookmarks state file {FileName} was not written: {Outcome}.", FileName, result.Outcome);

		return false;
	}
}
