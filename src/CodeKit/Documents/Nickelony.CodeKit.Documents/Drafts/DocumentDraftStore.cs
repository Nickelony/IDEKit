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
/// Keeps the unsaved text of documents in a folder the host names, one file per document, so a crash loses no typing.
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

	/// <summary>Creates a store that keeps the drafts of the documents of a reader in the folder at <paramref name="folderPath"/>.</summary>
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
	/// with the <see cref="DocumentOperationFailureCodes.WriteFailed"/> code.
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
	/// with the <see cref="DocumentOperationFailureCodes.DeleteFailed"/> code.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The returned task may complete synchronously, so a caller assumes neither a completed task nor a run off the
	/// calling thread. The draft that goes is the one of every spelling of the URI that the identity policy treats
	/// as the same document.
	/// </remarks>
	public Task<DocumentDraftResult> DeleteAsync(DocumentUri documentUri, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		if (cancellationToken.IsCancellationRequested)
			return Task.FromResult(new DocumentDraftResult(DocumentDraftOutcome.Canceled));

		try
		{
			File.Delete(GetDraftPath(documentUri));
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
	/// The drafts oldest first, and the draft files that could not be read; an absent folder holds no draft.
	/// </returns>
	/// <exception cref="OperationCanceledException">The read was canceled.</exception>
	public async Task<DocumentDraftReadResult> ReadAllAsync(CancellationToken cancellationToken = default)
	{
		if (!Directory.Exists(_folderPath))
			return new DocumentDraftReadResult([], []);

		List<DocumentDraft> drafts = [];
		List<string> unreadable = [];

		foreach (string path in Directory.EnumerateFiles(_folderPath, "*" + DraftFileSuffix))
		{
			cancellationToken.ThrowIfCancellationRequested();

			DocumentDraft? draft = await ReadFileAsync(path, cancellationToken).ConfigureAwait(false);

			if (draft is null)
				unreadable.Add(path);
			else
				drafts.Add(draft);
		}

		unreadable.Sort(StringComparer.Ordinal);

		return new DocumentDraftReadResult([.. drafts.OrderBy(static draft => draft.WrittenAt)], unreadable);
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

	private string GetDraftPath(DocumentUri documentUri)
	{
		byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(_identityPolicy.GetIdentityKey(documentUri)));

		return Path.Combine(_folderPath, Convert.ToHexString(hash)[..32] + DraftFileSuffix);
	}

	private static DocumentDraftResult Failed(string code, Exception? exception) =>
		new(DocumentDraftOutcome.Failed, new DocumentOperationFailure(code, exception?.Message ?? "The draft file could not be written.", exception));
}
