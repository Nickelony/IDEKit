using System.Text;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Performs the store's lock-free file work, resolving the stamp that each read, write or move leaves behind.
/// </summary>
/// <remarks>
/// <para>
/// Nothing here reads or changes document state, so the store calls it outside its state lock. A stamp that is read
/// after a write or a move is the baseline of the document only when it is the stamp of the content that was written or
/// moved, because another program can have written the file by then. A move whose destination has another content or
/// cannot be captured keeps the stamp the caller expected, so the retarget completes and the next write reports the
/// conflict.
/// </para>
/// <para>
/// Every operation classifies a failed read, write, move or delete by one rule,
/// <see cref="DocumentOperationFailure.FromException"/>, which a host can call too.
/// </para>
/// </remarks>
internal sealed class StampedFileWorker
{
	private readonly IDocumentFileSystem _fileSystem;
	private readonly StoreLifetime _lifetime;

	/// <param name="fileSystem">The file-system implementation used for reads, writes and stamp captures.</param>
	/// <param name="lifetime">The store lifetime, which a document read observes besides the caller's token.</param>
	internal StampedFileWorker(IDocumentFileSystem fileSystem, StoreLifetime lifetime)
	{
		_fileSystem = fileSystem;
		_lifetime = lifetime;
	}

	// Reads a tracked document's file under the lifetime-linked token, mapping a cancellation or a read
	// failure (including a path that is a folder) onto the outcome both read paths consult. The
	// caller decodes the read through DecodeContent so an encoding failure is reported after its own
	// pre-adoption checks, matching the order each caller documents.
	internal async Task<DocumentReadResult> ReadDocumentFileAsync(string filePath, CancellationToken cancellationToken)
	{
		try
		{
			using CancellationTokenSource linkedCancellation = _lifetime.CreateLinkedCancellation(cancellationToken);
			linkedCancellation.Token.ThrowIfCancellationRequested();

			FileReadResult file = await _fileSystem.ReadAsync(filePath, linkedCancellation.Token).ConfigureAwait(false);

			// A tracked file that was replaced by a folder is not a reloadable document: adopting it
			// as empty content would produce a document whose writes and deletes can never succeed.
			if (file.IsDirectory)
			{
				return DocumentReadResult.Failed(
					new DocumentOperationFailure(DocumentOperationFailureCodes.IsDirectory, "The path exists as a directory, not a file.")
				);
			}

			return DocumentReadResult.Read(file);
		}
		catch (OperationCanceledException)
		{
			return DocumentReadResult.Canceled();
		}
		catch (Exception exception)
		{
			return DocumentReadResult.Failed(
				DocumentOperationFailure.FromException(exception, DocumentOperationFailureCodes.ReadFailed)
			);
		}
	}

	// Decodes a read with the candidates that the selector chooses from the path and the bytes, or with the fallback list when there is no
	// selector, no bytes to look at, or the selector returned null. A selector problem says nothing about the file, so it reports the
	// operation's own failure code instead of a classified one. A cancellation is no failure and passes through. The encoding that the
	// document last decoded or wrote joins the end of the candidates when they lack it, so the store can always read back what it wrote
	// even when the selector, or the fallback, would not list that encoding for the bytes of this read.
	internal static DocumentOperationFailure? DecodeContent(
		FileReadResult file,
		TextFileFormat currentFormat,
		DocumentUri documentUri,
		Func<DocumentEncodingContext, IReadOnlyList<TextEncoding>?>? selector,
		IReadOnlyList<TextEncoding> fallback,
		TextEncoding? lastEncoding,
		string selectorFailureCode,
		out string content,
		out TextFileFormat fileFormat
	)
	{
		DocumentOperationFailure? selectionFailure = ChooseNoBomEncodings(
			selector,
			fallback,
			documentUri,
			file,
			failureCode: selectorFailureCode,
			out IReadOnlyList<TextEncoding> candidates
		);

		if (selectionFailure is not null)
		{
			content = string.Empty;
			fileFormat = default;

			return selectionFailure;
		}

		if (lastEncoding is { } last && !candidates.Contains(last))
			candidates = [.. candidates, last];

		return DecodeContent(file, currentFormat, noBomEncodings: candidates, out content, out fileFormat);
	}

	private static DocumentOperationFailure? ChooseNoBomEncodings(
		Func<DocumentEncodingContext, IReadOnlyList<TextEncoding>?>? selector,
		IReadOnlyList<TextEncoding> fallback,
		DocumentUri documentUri,
		FileReadResult file,
		string failureCode,
		out IReadOnlyList<TextEncoding> candidates
	)
	{
		candidates = fallback;

		if (selector is null || file.RawBytes is not { } bytes)
			return null;

		try
		{
			IReadOnlyList<TextEncoding>? chosen = selector(new DocumentEncodingContext(documentUri, bytes));

			if (chosen is null)
				return null;

			TextFileCodec.ValidateNoBomEncodings(chosen, nameof(DocumentOpenOptions.SelectNoBomEncodings));

			candidates = chosen;
			return null;
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			return new DocumentOperationFailure(failureCode, $"{nameof(DocumentOpenOptions.SelectNoBomEncodings)} failed: {exception.Message}", exception);
		}
	}

	// Decodes a read into the content and format to adopt, and returns null when the decode succeeded; otherwise, the failure
	// to report. A decode failure is an encoding problem, not a read problem, so every operation that decodes reports
	// InvalidEncoding for the same root cause, and an encoding that the process cannot resolve reports EncodingUnavailable.
	internal static DocumentOperationFailure? DecodeContent(
		FileReadResult file,
		TextFileFormat currentFormat,
		IReadOnlyList<TextEncoding> noBomEncodings,
		out string content,
		out TextFileFormat fileFormat
	)
	{
		// Bytes that look binary are refused before any candidate encoding sees them, because most encodings would decode a zero
		// byte as text.
		if (file.RawBytes is { } bytes && TextFileCodec.LooksBinary(bytes.Span, noBomEncodings))
		{
			content = string.Empty;
			fileFormat = default;

			return new DocumentOperationFailure(DocumentOperationFailureCodes.BinaryFile, "The file is binary, so it has no text to show.");
		}

		try
		{
			content = file.ResolveContent(currentFormat, noBomEncodings, out fileFormat);
			return null;
		}
		catch (DecoderFallbackException exception)
		{
			content = string.Empty;
			fileFormat = default;

			return new DocumentOperationFailure(DocumentOperationFailureCodes.InvalidEncoding, exception.Message, exception);
		}
		catch (EncodingUnavailableException exception)
		{
			content = string.Empty;
			fileFormat = default;

			return new DocumentOperationFailure(DocumentOperationFailureCodes.EncodingUnavailable, exception.Message, exception);
		}
	}

	// Encodes the content and hands it to the single conditional write, which owns the temporary file and its cleanup. The
	// stamp and the failure are both null unless the replacement succeeded. After a successful replacement, the stamp is null
	// exactly when the failure is present, and the callers report that as ReplacementStateUnknown rather than as a false baseline.
	internal async Task<(FileWriteResult Replacement, FileStamp? ResolvedStamp, DocumentOperationFailure? StampFailure)> WriteReplacementAsync(
		string filePath,
		string content,
		TextFileFormat fileFormat,
		FileStamp expectedStamp,
		CancellationToken cancellationToken
	)
	{
		// The write destination is the normalized file path rather than the caller-supplied display
		// spelling, so the write stays on the document's volume regardless of how the host spelled the
		// path; the file-system implementation chooses how to stage the bytes.
		byte[] bytes = TextFileCodec.Encode(content, fileFormat.Encoding, fileFormat.HasBom);

		FileWriteResult replacement = await _fileSystem
			.WriteAsync(path: filePath, content: bytes, expectedStamp, cancellationToken)
			.ConfigureAwait(false);

		FileStamp? resolvedStamp = null;
		DocumentOperationFailure? stampFailure = null;

		if (replacement.Outcome == FileWriteOutcome.Replaced)
		{
			(resolvedStamp, stampFailure) = await ResolveReplacementStampAsync(replacement, filePath, content, bytes, cancellationToken)
				.ConfigureAwait(false);
		}

		return (replacement, resolvedStamp, stampFailure);
	}

	// A move across volumes can give the file a new write time, so the baseline is the stamp of the destination: the next write does not
	// conflict with the store's own move then. IDocumentFileSystem.MoveAsync reports it only optionally, and no move of a folder does. A
	// destination that holds another content was written by another program, so the document keeps the stamp of the content that it knows.
	internal async Task<FileStamp> ResolveMovedStampAsync(
		string path,
		FileStamp? reportedStamp,
		FileStamp expectedStamp,
		CancellationToken cancellationToken
	)
	{
		try
		{
			FileStamp movedStamp = reportedStamp ?? await _fileSystem.CaptureStampAsync(path, cancellationToken).ConfigureAwait(false);

			return FileStampReader.HasSameContent(movedStamp, expectedStamp) ? movedStamp : expectedStamp;
		}
		catch (Exception)
		{
			// The move already completed, so an unreadable destination must not fail the rename; the
			// identity is retargeted and the baseline degrades to the request's expectation.
			return expectedStamp;
		}
	}

	// Re-captures the descendant stamps in order and returns the first one that differs from the stamp the store tracks,
	// together with its file path; null when every descendant is unchanged.
	internal async Task<(string FilePath, FileStamp Stamp)?> FindChangedDescendantStampAsync(
		IReadOnlyList<string> filePaths,
		IReadOnlyList<FileStamp> expectedStamps,
		CancellationToken cancellationToken
	)
	{
		for (int index = 0; index < filePaths.Count; index++)
		{
			FileStamp observedStamp = await _fileSystem.CaptureStampAsync(filePaths[index], cancellationToken).ConfigureAwait(false);

			if (observedStamp != expectedStamps[index])
				return (filePaths[index], observedStamp);
		}

		return null;
	}

	// The replacement completed but its final state could not be established: callers report
	// ReplacementStateUnknown rather than installing a false baseline. The re-capture exception is
	// carried through so the indeterminate state can be diagnosed after the fact.
	private static DocumentOperationFailure CreateUnknownReplacementStampFailure(Exception captureFailure)
	{
		const string message = "The replacement completed but its resulting file stamp could not be captured:";

		return new DocumentOperationFailure(
			DocumentOperationFailureCodes.ReplacementStateUnknown,
			$"{message} {captureFailure.Message}",
			captureFailure
		);
	}

	// A replacement may report no stamp, because IDocumentFileSystem.WriteAsync documents it as optional. The file is read back then, with its
	// stamp, so the next write does not conflict with the store's own replacement. A failed read and a file that holds something else by now
	// are an unknown state, with the failure carried so that the state can be diagnosed.
	private async Task<(FileStamp? Stamp, DocumentOperationFailure? StampFailure)> ResolveReplacementStampAsync(
		FileWriteResult replacement,
		string path,
		string content,
		byte[] bytes,
		CancellationToken cancellationToken
	)
	{
		if (replacement.ObservedOnDiskStamp.HasValue)
			return (replacement.ObservedOnDiskStamp, null);

		try
		{
			FileReadResult file = await _fileSystem.ReadAsync(path, cancellationToken).ConfigureAwait(false);

			bool holdsTheContent =
				file.OnDiskStamp.Exists
				&& (file.RawBytes is { } rawBytes ? rawBytes.Span.SequenceEqual(bytes) : string.Equals(file.Content, content, StringComparison.Ordinal));

			return holdsTheContent ? (file.OnDiskStamp, null) : (null, CreateUnknownReplacementStampFailure(new IOException("The file changed meanwhile.")));
		}
		catch (Exception exception)
		{
			// The replacement itself already completed, so a failed or canceled re-capture means that the stamp is unknown,
			// not that the write was canceled.
			return (null, CreateUnknownReplacementStampFailure(exception));
		}
	}
}
