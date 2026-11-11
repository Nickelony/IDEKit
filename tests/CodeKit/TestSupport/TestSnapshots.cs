using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Testing;

/// <summary>Creates document snapshots for tests that only need a well-formed snapshot.</summary>
internal static class TestSnapshots
{
	/// <summary>The file format shared by the test snapshots (UTF-8 without a byte-order mark, LF line terminators).</summary>
	public static TextFileFormat FileFormat { get; } = new(TextEncoding.Utf8, false, LineTerminatorStyle.Lf);

	/// <summary>Creates a clean snapshot of the document that a test names the way <see cref="TestDocumentUris.Of"/> reads it.</summary>
	/// <param name="document">A fully qualified path, a URI, or a bare name; the text doubles as the display path.</param>
	/// <param name="content">The snapshot content.</param>
	/// <param name="version">The logical and persisted version; the default is zero.</param>
	/// <param name="documentKey">The document incarnation; a new one when omitted.</param>
	public static DocumentSnapshot Create(string document, string content, long version = 0, DocumentKey? documentKey = null) =>
		Create(documentUri: TestDocumentUris.Of(document), content, version, documentKey, displayPath: document);

	/// <summary>Creates a clean snapshot of a document URI whose text doubles as its display path.</summary>
	/// <param name="documentUri">The document URI.</param>
	/// <param name="content">The snapshot content.</param>
	/// <param name="version">The logical and persisted version; the default is zero.</param>
	/// <param name="documentKey">The document incarnation; a new one when omitted.</param>
	/// <param name="displayPath">The display path; the local path or the text of the URI when omitted.</param>
	public static DocumentSnapshot Create(
		DocumentUri documentUri,
		string content,
		long version = 0,
		DocumentKey? documentKey = null,
		string? displayPath = null
	)
	{
		return new(
			DocumentKey: documentKey ?? new DocumentKey(Guid.NewGuid()),
			documentUri,
			DisplayPath: displayPath ?? documentUri.LocalPath ?? documentUri.ToString(),
			version,
			PersistedVersion: version,
			IsDirty: false,
			Text: new StringTextSnapshot(content),
			FileFormat,
			OnDiskStamp: FileStamp.Missing
		);
	}
}
