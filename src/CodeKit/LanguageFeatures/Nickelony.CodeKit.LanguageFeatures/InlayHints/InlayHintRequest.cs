using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.InlayHints;

/// <summary>Describes an inlay-hint request for the range of a document snapshot that an editor shows.</summary>
/// <remarks>
/// Record equality compares the document URI, the text and the range.
/// </remarks>
public sealed record InlayHintRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <param name="range">The range of the text to list the hints of; an empty range lists none.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="range"/> does not fit within <paramref name="documentText"/>.
	/// </exception>
	public InlayHintRequest(DocumentUri documentUri, string documentText, TextRange range)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		TextOffsetValidation.ValidateRange(textLength: documentText.Length, range, parameterName: nameof(range), rangeDescription: "inlay hint");

		DocumentUri = documentUri;
		DocumentText = documentText;
		Range = range;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }

	/// <summary>The range of the text to list the hints of.</summary>
	public TextRange Range { get; }
}
