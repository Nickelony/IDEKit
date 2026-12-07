using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Drafts;

/// <summary>
/// Keeps the unsaved text of documents in a folder the host names, one file per document, so a crash loses at most the
/// typing since the last write of its draft.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Each write is atomic: it stages the file beside its final name, so a crash leaves the previous draft
/// or the complete new one, never a partial file.
/// </description>
/// </item>
/// <item>
/// <description>
/// The host owns the folder, which it places in the user's data, with one folder per workspace
/// when the host has several, because the store lists every draft in it.
/// </description>
/// </item>
/// <item><description>The store creates the folder when it writes the first draft.</description></item>
/// <item>
/// <description>
/// A draft is named for a hash of the identity key of its document under the identity policy of the documents the store
/// serves, so every spelling that the policy treats as one document shares one file, and a write replaces its earlier
/// draft. A draft keeps the URI as the document had it, and <see cref="ReadAllAsync"/> returns that spelling.
/// </description>
/// </item>
/// <item>
/// <description>
/// An earlier version named the file for a hash of the URI text as the document had it. The store still reads such a
/// draft; a write or a delete of the same URI also removes the file under the earlier name, and when both names hold
/// a draft of one document, <see cref="ReadAllAsync"/> returns only the one under the current name.
/// </description>
/// </item>
/// <item>
/// <description>
/// A write or a delete also removes the earlier-named drafts of every other spelling of the document that the last
/// <see cref="ReadAllAsync"/> found, so a host that restores such a draft under another spelling of its document and
/// writes it leaves no stale draft to return after the document is saved and its draft deleted.
/// </description>
/// </item>
/// </list>
/// The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreConcurrencyGuide.md#drafts">document store concurrency guide</see>
/// owns the file rules,
/// and the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsHistoryGuide.md#autosave-and-drafts">autosave and drafts</see>
/// section covers the synchronizer that keeps drafts current and the restore that offers them back.
/// </remarks>
public sealed class DocumentDraftStore
{
	private const string DraftFileSuffix = ".draft.json";

	private readonly DocumentIdentityPolicy _identityPolicy;
	private readonly string _folderPath;
	private readonly AtomicFileWriter _writer;

	// The earlier-named files that the last read found, by identity key: the earlier-named files of each document. Only an
	// earlier version writes such a file, so the entries only shrink after a read.
	private readonly ConcurrentDictionary<string, string[]> _earlierNamedPaths = new(StringComparer.Ordinal);

	/// <summary>
	/// Creates a store that keeps the drafts of the documents of a reader in the folder at <paramref name="folderPath"/>.
	/// </summary>
	/// <param name="documents">
	/// The documents the drafts belong to, whose <see cref="IDocumentReader.Options"/> identity policy decides which
	/// spellings of a URI share a draft.
	/// </param>
	/// <param name="folderPath">The absolute path of the folder that holds the drafts.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documents"/> or <paramref name="folderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="folderPath"/> is blank or not an absolute path.</exception>
	public DocumentDraftStore(IDocumentReader documents, string folderPath)
		: this(documents ?? throw new ArgumentNullException(nameof(documents)), folderPath, new AtomicFileWriter()) { }

	// The writer is the seam that lets a test fail a write without a full disk.
	internal DocumentDraftStore(IDocumentReader documents, string folderPath, AtomicFileWriter writer)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

		if (!Path.IsPathFullyQualified(folderPath))
			throw new ArgumentException("The folder path must be absolute.", nameof(folderPath));

		_identityPolicy = documents.Options.IdentityPolicy;
		_folderPath = Path.GetFullPath(folderPath);
		_writer = writer;
	}

	/// <summary>Writes the text of a document as its draft, replacing the draft it had.</summary>
	/// <param name="snapshot">The document whose text, format and base file stamp the draft keeps.</param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>
	/// <see cref="DocumentDraftOutcome.Written"/>, <see cref="DocumentDraftOutcome.Canceled"/>,
	/// or <see cref="DocumentDraftOutcome.Failed"/>
	/// with the <see cref="DocumentOperationFailureCodes.WriteFailed"/> code, or
	/// <see cref="DocumentOperationFailureCodes.AccessDenied"/> when the process may not write the folder or the file.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	public async Task<DocumentDraftResult> WriteAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		var file = new DocumentDraftFile
		{
			Uri = snapshot.DocumentUri.ToString(),
			DisplayName = snapshot.DisplayName,
			Content = snapshot.Content,
			CodePage = snapshot.FileFormat.Encoding.CodePage,
			HasBom = snapshot.FileFormat.HasBom,
			LineTerminatorStyle = snapshot.FileFormat.LineTerminatorStyle,
			BaseExists = snapshot.OnDiskStamp.Exists,
			BaseLength = snapshot.OnDiskStamp.Length,
			BaseLastWriteTimeUtc = snapshot.OnDiskStamp.LastWriteTimeUtc,
			BaseContentHash = snapshot.OnDiskStamp.ContentHash,
			WrittenAt = DateTimeOffset.UtcNow,
		};

		try
		{
			Directory.CreateDirectory(_folderPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return Failed(DocumentOperationFailureCodes.WriteFailed, exception);
		}

		byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(file, DocumentDraftSerialization.Default.DocumentDraftFile);

		AtomicWriteResult written = await _writer
			.WriteAsync(GetDraftPath(snapshot.DocumentUri), bytes, cancellationToken: cancellationToken)
			.ConfigureAwait(false);

		if (written.Outcome == AtomicWriteOutcome.Written)
		{
			RemoveLegacyDraft(snapshot.DocumentUri);
			RemoveRememberedDrafts(snapshot.DocumentUri);
		}

		return written.Outcome switch
		{
			AtomicWriteOutcome.Written => new DocumentDraftResult(DocumentDraftOutcome.Written),
			AtomicWriteOutcome.Canceled => new DocumentDraftResult(DocumentDraftOutcome.Canceled),
			_ => Failed(DocumentOperationFailureCodes.WriteFailed, written.Exception),
		};
	}

	/// <summary>Deletes the draft of a document, if it has one.</summary>
	/// <param name="documentUri">The document whose draft goes.</param>
	/// <param name="cancellationToken">A token that can cancel the delete.</param>
	/// <returns>
	/// <see cref="DocumentDraftOutcome.Deleted"/> whether
	/// or not a draft existed, <see cref="DocumentDraftOutcome.Canceled"/>,
	/// or <see cref="DocumentDraftOutcome.Failed"/>
	/// with the <see cref="DocumentOperationFailureCodes.DeleteFailed"/> code, or
	/// <see cref="DocumentOperationFailureCodes.AccessDenied"/> when the process may not delete the file.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The returned task may complete synchronously, so a caller assumes neither a completed task nor a run off the
	/// calling thread. The draft that goes is the one of every spelling of the URI that the identity policy treats
	/// as the same document, and the one that an earlier version wrote for the URI as given, under its earlier name.
	/// The earlier-named drafts of every other spelling that the last <see cref="ReadAllAsync"/> found go too, so none
	/// comes back from a later read. That removal is best-effort: a file that cannot be removed stays until the next
	/// write or delete of the document.
	/// </remarks>
	public Task<DocumentDraftResult> DeleteAsync(DocumentUri documentUri, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		if (cancellationToken.IsCancellationRequested)
			return Task.FromResult(new DocumentDraftResult(DocumentDraftOutcome.Canceled));

		try
		{
			File.Delete(GetDraftPath(documentUri));
			File.Delete(GetLegacyDraftPath(documentUri));

			RemoveRememberedDrafts(documentUri);

			return Task.FromResult(new DocumentDraftResult(DocumentDraftOutcome.Deleted));
		}
		catch (DirectoryNotFoundException)
		{
			// The folder is created with the first draft, so an absent folder holds no draft to delete.
			return Task.FromResult(new DocumentDraftResult(DocumentDraftOutcome.Deleted));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return Task.FromResult(Failed(DocumentOperationFailureCodes.DeleteFailed, exception));
		}
	}

	/// <summary>Reads every draft in the folder.</summary>
	/// <param name="cancellationToken">A token that can cancel the read.</param>
	/// <returns>
	/// The drafts oldest first, and the draft files that could not be read; an absent folder holds no draft, and a
	/// folder that vanishes during the read holds none either. A folder that cannot be listed reports its
	/// <see cref="DocumentDraftReadResult.Failure"/>, with the drafts that were read before the listing failed.
	/// </returns>
	/// <exception cref="OperationCanceledException">The read was canceled.</exception>
	public async Task<DocumentDraftReadResult> ReadAllAsync(CancellationToken cancellationToken = default)
	{
		if (!Directory.Exists(_folderPath))
		{
			_earlierNamedPaths.Clear();

			return new DocumentDraftReadResult([], []);
		}

		List<(DocumentDraft Draft, string Path, bool IsCurrentName)> read = [];
		List<string> unreadable = [];
		DocumentOperationFailure? failure = null;

		try
		{
			await ReadFolderAsync(read, unreadable, cancellationToken).ConfigureAwait(false);
		}
		catch (DirectoryNotFoundException)
		{
			// The folder vanished after the existence probe, so it holds no draft.
			read.Clear();
			unreadable.Clear();
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			failure = DocumentOperationFailure.FromException(exception, DocumentOperationFailureCodes.ReadFailed);
		}

		unreadable.Sort(StringComparer.Ordinal);
		RememberEarlierNamedPaths(read);

		// A draft that an earlier version wrote stays until a write or a delete replaces it, so a document that was edited
		// after the upgrade has two files, and only the one under the current name holds its newer text.
		HashSet<string> current = [.. read.Where(static entry => entry.IsCurrentName).Select(entry => GetIdentityKey(entry.Draft))];

		IEnumerable<DocumentDraft> drafts = read
			.Where(entry => entry.IsCurrentName || !current.Contains(GetIdentityKey(entry.Draft)))
			.Select(static entry => entry.Draft)
			.OrderBy(static draft => draft.WrittenAt);

		return new DocumentDraftReadResult([.. drafts], unreadable) { Failure = failure };
	}

	private async Task ReadFolderAsync(
		List<(DocumentDraft Draft, string Path, bool IsCurrentName)> read,
		List<string> unreadable,
		CancellationToken cancellationToken
	)
	{
		foreach (string path in Directory.EnumerateFiles(_folderPath, "*" + DraftFileSuffix))
		{
			cancellationToken.ThrowIfCancellationRequested();

			DocumentDraft? draft = await ReadFileAsync(path, cancellationToken).ConfigureAwait(false);

			if (draft is null)
			{
				unreadable.Add(path);
				continue;
			}

			bool isCurrentName = string.Equals(Path.GetFileName(path), GetDraftFileName(draft.DocumentUri), StringComparison.OrdinalIgnoreCase);

			read.Add((draft, path, isCurrentName));
		}
	}

	private static async Task<DocumentDraft?> ReadFileAsync(string path, CancellationToken cancellationToken)
	{
		try
		{
			byte[] bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
			DocumentDraftFile? file = JsonSerializer.Deserialize(bytes, DocumentDraftSerialization.Default.DocumentDraftFile);

			// A file that holds a document URI that is not valid is reported by its path as well.
			if (file is null || !DocumentUri.TryParse(file.Uri, FileUriAuthorityPolicy.AllowRemote, out DocumentUri? documentUri))
				return null;

			var format = new TextFileFormat(
				Encoding: TextEncoding.FromCodePage(file.CodePage),
				HasBom: file.HasBom,
				LineTerminatorStyle: file.LineTerminatorStyle
			);

			var stamp = new FileStamp(
				Exists: file.BaseExists,
				Length: file.BaseLength,
				LastWriteTimeUtc: file.BaseLastWriteTimeUtc,
				ContentHash: file.BaseContentHash
			);

			return new DocumentDraft(
				documentUri,
				DisplayName: file.DisplayName,
				Content: file.Content,
				FileFormat: format,
				BaseStamp: stamp,
				WrittenAt: file.WrittenAt
			);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception)
		{
			// A file that does not parse, names an encoding the process cannot resolve, or cannot be opened is reported by its path,
			// so the caller can act on it.
			return null;
		}
	}

	private string GetDraftPath(DocumentUri documentUri) => Path.Combine(_folderPath, GetDraftFileName(documentUri));

	// The name an earlier version gave the draft of the URI as given, which a draft of the identity key replaces.
	private string GetLegacyDraftPath(DocumentUri documentUri) => Path.Combine(_folderPath, GetFileName(documentUri.ToString()));

	private string GetDraftFileName(DocumentUri documentUri) => GetFileName(_identityPolicy.GetIdentityKey(documentUri));

	private static string GetFileName(string text)
	{
		byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));

		return Convert.ToHexString(hash)[..32] + DraftFileSuffix;
	}

	private string GetIdentityKey(DocumentDraft draft) => _identityPolicy.GetIdentityKey(draft.DocumentUri);

	// The new draft is written already, and a listing returns it instead of a file under the earlier name, so a failure to
	// remove that file leaves a harmless duplicate and not a failed write. A URI whose key is its own text has one name.
	private void RemoveLegacyDraft(DocumentUri documentUri)
	{
		string legacyPath = GetLegacyDraftPath(documentUri);

		if (string.Equals(legacyPath, GetDraftPath(documentUri), StringComparison.OrdinalIgnoreCase))
			return;

		try
		{
			File.Delete(legacyPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
	}

	// An earlier version named a draft for a hash of its URI text as given. A file under any other name is never remembered,
	// because it could be the current draft of another document, which a write or a delete here must not remove.
	private static bool IsEarlierName(string path, DocumentDraft draft) =>
		string.Equals(Path.GetFileName(path), GetFileName(draft.DocumentUri.ToString()), StringComparison.OrdinalIgnoreCase);

	// Replaces what the store remembers with the earlier-named files of the read, by the identity key of their document.
	private void RememberEarlierNamedPaths(List<(DocumentDraft Draft, string Path, bool IsCurrentName)> read)
	{
		Dictionary<string, string[]> found = read
			.Where(entry => !entry.IsCurrentName && IsEarlierName(entry.Path, entry.Draft))
			.GroupBy(entry => GetIdentityKey(entry.Draft), StringComparer.Ordinal)
			.ToDictionary(static group => group.Key, static group => group.Select(static entry => entry.Path).ToArray(), StringComparer.Ordinal);

		foreach (string key in _earlierNamedPaths.Keys)
		{
			if (!found.ContainsKey(key))
				_earlierNamedPaths.TryRemove(key, out _);
		}

		foreach ((string key, string[] paths) in found)
			_earlierNamedPaths[key] = paths;
	}

	// TryRemove hands the files to one caller, so a write and a delete that run together do not both act. A file that cannot be
	// removed is remembered again, so the next write or delete of the document retries it. Until then it stays, shadowed by
	// the current draft while that exists, and a read returns it once the document's draft is deleted.
	private void RemoveRememberedDrafts(DocumentUri documentUri)
	{
		string key = _identityPolicy.GetIdentityKey(documentUri);

		if (!_earlierNamedPaths.TryRemove(key, out string[]? paths))
			return;

		List<string> kept = [];

		foreach (string path in paths)
		{
			try
			{
				File.Delete(path);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				kept.Add(path);
			}
		}

		if (kept.Count > 0)
			_earlierNamedPaths.AddOrUpdate(key, [.. kept], (_, current) => [.. current, .. kept]);
	}

	// A permission failure reads as AccessDenied, like every other path of the store; anything else keeps the operation's code.
	private static DocumentDraftResult Failed(string fallbackCode, Exception? exception) =>
		new(
			DocumentDraftOutcome.Failed,
			exception is null
				? new DocumentOperationFailure(fallbackCode, "The draft file could not be written.")
				: DocumentOperationFailure.FromException(exception, fallbackCode)
		);
}
