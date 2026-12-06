using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

/// <summary>Describes a document-symbol request against an immutable document snapshot.</summary>
/// <remarks>
/// The request asks for the whole outline of the document. A host that narrows the outline by a name applies
/// <see cref="DocumentSymbolFilter.FilterByName"/> to the answer.
/// </remarks>
public sealed record DocumentSymbolRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to. A local provider may ignore it.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	public DocumentSymbolRequest(DocumentUri documentUri, string documentText)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		DocumentUri = documentUri;
		DocumentText = documentText;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }
}
