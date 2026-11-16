using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.SelectionRanges;

/// <summary>Describes a request for the ranges that enclose a document offset.</summary>
public sealed record SelectionRangeRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to. A local provider may ignore it.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <param name="offset">
	/// The zero-based UTF-16 offset within <paramref name="documentText"/> to answer the enclosing ranges of.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="offset"/> is negative or greater than the length of <paramref name="documentText"/>.
	/// </exception>
	public SelectionRangeRequest(DocumentUri documentUri, string documentText, int offset)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		TextOffsetValidation.ValidateOffset(documentText, offset, parameterName: nameof(offset), offsetDescription: "selection");

		DocumentUri = documentUri;
		DocumentText = documentText;
		Offset = offset;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }

	/// <summary>
	/// The zero-based UTF-16 offset within <see cref="DocumentText"/> to answer the enclosing ranges of.
	/// </summary>
	public int Offset { get; }
}
