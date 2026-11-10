namespace Nickelony.Lsp.Provider;

/// <summary>Captures the current synchronized state of a tracked document.</summary>
internal sealed class MirroredDocumentSnapshot
{
	/// <param name="filePath">The normalized local file path.</param>
	/// <param name="uri">The corresponding file URI sent to the language server.</param>
	/// <param name="content">The current document text.</param>
	/// <param name="version">The local synchronization version.</param>
	/// <param name="documentUri">
	/// The URI the host supplied for the document, or <see langword="null"/> when the document is named by <paramref name="filePath"/>.
	/// </param>
	internal MirroredDocumentSnapshot(string filePath, string uri, string content, int version, DocumentUri? documentUri = null)
	{
		FilePath = filePath;
		Uri = uri;
		Content = content;
		Version = version;
		DocumentUri = documentUri ?? DocumentUri.FromLocalPath(filePath);
	}

	/// <summary>The normalized local file path.</summary>
	internal string FilePath { get; }

	/// <summary>The URI the host supplied for the document, which the provider's document-scoped events carry.</summary>
	internal DocumentUri DocumentUri { get; }

	/// <summary>The file URI sent to the language server for this document.</summary>
	internal string Uri { get; }

	internal string Content { get; }

	/// <summary>The local synchronization version.</summary>
	internal int Version { get; }
}
