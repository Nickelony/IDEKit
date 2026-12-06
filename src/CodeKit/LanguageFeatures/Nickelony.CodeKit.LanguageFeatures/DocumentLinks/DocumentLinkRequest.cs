using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.DocumentLinks;

/// <summary>Describes a document-link request against an immutable document snapshot.</summary>
/// <remarks>
/// The request carries only the document snapshot and its identifier,
/// as <see cref="Folding.FoldingRangeRequest"/> does. Record equality compares the document URI and the text.
/// </remarks>
public sealed record DocumentLinkRequest
{
	/// <param name="documentUri">
	/// The URI of the document the text belongs to. A local provider may use it to resolve a relative target.
	/// </param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	public DocumentLinkRequest(DocumentUri documentUri, string documentText)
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
