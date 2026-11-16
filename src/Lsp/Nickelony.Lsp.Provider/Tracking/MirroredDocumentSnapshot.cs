namespace Nickelony.Lsp.Provider;

/// <summary>Captures the current synchronized state of a tracked document.</summary>
internal sealed class MirroredDocumentSnapshot
{
	/// <param name="documentUri">
	/// The URI the document is tracked and mirrored under, which is the text the language server sees.
	/// </param>
	/// <param name="content">The current document text.</param>
	/// <param name="version">The local synchronization version.</param>
	/// <param name="hostDocumentUri">
	/// The URI the host last opened or renamed
	/// the document with, or <see langword="null"/> when it is <paramref name="documentUri"/>.
	/// </param>
	internal MirroredDocumentSnapshot(DocumentUri documentUri, string content, int version, DocumentUri? hostDocumentUri = null)
	{
		DocumentUri = documentUri;
		HostDocumentUri = hostDocumentUri ?? documentUri;
		Content = content;
		Version = version;
	}

	/// <summary>The URI the document is tracked under, whose text is the URI sent to the language server.</summary>
	/// <remarks>
	/// It is the first spelling the provider saw for the document, or the spelling of its last rename, so the server
	/// sees one URI for the document.
	/// </remarks>
	internal DocumentUri DocumentUri { get; }

	/// <summary>
	/// The URI the host last opened or renamed the document with, which the provider's document-scoped events carry.
	/// </summary>
	internal DocumentUri HostDocumentUri { get; }

	internal string Content { get; }

	/// <summary>The local synchronization version.</summary>
	internal int Version { get; }
}
