using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Formatting;

/// <summary>Describes a request to format a range of a document.</summary>
public sealed record RangeFormattingRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to. A local provider may ignore it.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <param name="range">
	/// The span of <paramref name="documentText"/> to format, whose offsets are zero-based UTF-16 code units.
	/// </param>
	/// <param name="options">The formatting options.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/>, <paramref name="documentText"/> or <paramref name="options"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="range"/> does not lie within <paramref name="documentText"/>.
	/// </exception>
	public RangeFormattingRequest(DocumentUri documentUri, string documentText, TextRange range, FormattingOptions options)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		ArgumentNullException.ThrowIfNull(documentText);
		ArgumentNullException.ThrowIfNull(options);

		TextOffsetValidation.ValidateRange(textLength: documentText.Length, range, parameterName: nameof(range), rangeDescription: "formatting");

		DocumentUri = documentUri;
		DocumentText = documentText;
		Range = range;
		Options = options;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }

	/// <summary>The span of <see cref="DocumentText"/> to format.</summary>
	public TextRange Range { get; }

	/// <summary>The formatting options.</summary>
	public FormattingOptions Options { get; }
}
