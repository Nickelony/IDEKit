using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.WorkspaceState;

namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>Persists bookmarked line numbers in one state file of a workspace, for every document the workspace holds.</summary>
/// <remarks>
/// <para>
/// The store keeps the bookmarks of all documents in the file <c>bookmarks.json</c> of the state folder of a <see cref="WorkspaceStateStore"/>,
/// so a project folder gains no file per document, and the file follows the workspace when the state folder is part of it. The document identifier
/// is the path of the document's file. A document below the root folder of the workspace is stored under its path from the root,
/// so a workspace that is copied or moved keeps its bookmarks, and a document elsewhere is stored under its full path. The numbers are persisted
/// sorted and de-duplicated, and a bookmark model matches them against the document's lines when it restores them, so edits between a save
/// and a restore can move a bookmark to a different line.
/// </para>
/// <para>
/// A save changes the entry of its document and keeps the rest of the file, and the writes of one process to the file take turns whichever
/// store they go through. A file that does not parse, or that another version of the host wrote in a form this one does not know, makes a load
/// and a save report <see langword="false"/> and stays as it is, so an older host never destroys what a newer one stored. Another process that saves
/// the same file is not coordinated: a save reads the file again when it changed before the publish, and a save that lands during the publish
/// itself is lost. Use <see cref="BookmarkSidecarStore"/> for a host that has no workspace.
/// </para>
/// </remarks>
public sealed class BookmarkWorkspaceStore : IBookmarkStore
{
	/// <summary>The name of the state file that holds the bookmarks of the workspace.</summary>
	internal const string FileName = "bookmarks.json";

	private static readonly JsonTypeInfo<BookmarkStateFile> s_typeInfo = BookmarkStateSerialization.Default.BookmarkStateFile;

	private readonly WorkspaceStateStore _workspaceState;
	private readonly StringComparer _keyComparer;

	/// <param name="workspaceState">The state of the workspace whose documents the store keeps bookmarks for.</param>
	/// <exception cref="ArgumentNullException"><paramref name="workspaceState"/> is <see langword="null"/>.</exception>
	public BookmarkWorkspaceStore(WorkspaceStateStore workspaceState)
	{
		ArgumentNullException.ThrowIfNull(workspaceState);

		_workspaceState = workspaceState;
		_keyComparer = workspaceState.PathComparison.Comparer;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// An identifier that is not a fully qualified path reports <see langword="false"/>. Entries below one are ignored
	/// while at least one valid entry remains; a set whose entries are all below one is rejected as a caller bug, so the stored numbers stay
	/// untouched instead of being removed. An empty set removes the entry of the document and creates no file when none exists.
	/// </remarks>
	public bool TrySave(string documentId, IReadOnlyList<int> bookmarkLineNumbers)
	{
		ArgumentNullException.ThrowIfNull(documentId);
		ArgumentNullException.ThrowIfNull(bookmarkLineNumbers);

		if (!_workspaceState.TryGetKey(documentId, out string key) || BookmarkLineNormalizer.Normalize(bookmarkLineNumbers) is not { } lineNumbers)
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
	/// A document with no stored entry loads as an empty list, so a missing file, an empty set and a document that was never saved read alike.
	/// </remarks>
	public bool TryLoad(string documentId, out IReadOnlyList<int> bookmarkLineNumbers)
	{
		ArgumentNullException.ThrowIfNull(documentId);

		bookmarkLineNumbers = [];

		if (!_workspaceState.TryGetKey(documentId, out string key))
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

			default:
				return false;
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The entry of the old document is stored under the key of the new one and removed from the old key in one publish of the file,
	/// so a failure leaves the entry where it was. A document with no entry removes the entry of the new key, because the new key holds exactly
	/// what the old one held. An identifier that is not a fully qualified path reports <see langword="false"/>.
	/// </remarks>
	public bool TryRename(string oldDocumentId, string newDocumentId)
	{
		ArgumentNullException.ThrowIfNull(oldDocumentId);
		ArgumentNullException.ThrowIfNull(newDocumentId);

		if (!_workspaceState.TryGetKey(oldDocumentId, out string oldKey) || !_workspaceState.TryGetKey(newDocumentId, out string newKey))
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

		return !unsupported && result.Outcome is WorkspaceStateWriteOutcome.Written or WorkspaceStateWriteOutcome.Unchanged;
	}
}
