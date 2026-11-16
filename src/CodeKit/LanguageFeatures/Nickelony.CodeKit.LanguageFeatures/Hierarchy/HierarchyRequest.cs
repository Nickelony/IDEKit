using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Hierarchy;

/// <summary>Describes a request to prepare the hierarchy of the symbol at a document offset.</summary>
public sealed record HierarchyRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <param name="symbolOffset">
	/// The zero-based UTF-16 offset of the symbol within <paramref name="documentText"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="symbolOffset"/> is negative or greater than the length of <paramref name="documentText"/>.
	/// </exception>
	public HierarchyRequest(DocumentUri documentUri, string documentText, int symbolOffset)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		TextOffsetValidation.ValidateOffset(documentText, offset: symbolOffset, parameterName: nameof(symbolOffset), offsetDescription: "symbol");

		DocumentUri = documentUri;
		DocumentText = documentText;
		SymbolOffset = symbolOffset;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }

	/// <summary>The zero-based UTF-16 offset of the symbol within <see cref="DocumentText"/>.</summary>
	public int SymbolOffset { get; }
}
