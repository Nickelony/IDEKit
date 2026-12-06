using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.DocumentColors;

/// <summary>Describes a request for the ways to write a color in place of the text that stands for it.</summary>
/// <remarks>
/// Record equality compares the document URI, the text, the range and the color.
/// </remarks>
public sealed record ColorPresentationRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <param name="range">The span of the text that stands for the color now.</param>
	/// <param name="color">
	/// The color to present, which is the color the text stands for or the one a picker chose to replace it.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="range"/> does not fit within <paramref name="documentText"/>,
	/// or <paramref name="color"/> has a channel outside 0 to 1.
	/// </exception>
	public ColorPresentationRequest(DocumentUri documentUri, string documentText, TextRange range, RgbColor color)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		TextOffsetValidation.ValidateRange(textLength: documentText.Length, range, parameterName: nameof(range), rangeDescription: "color");

		DocumentColorValidation.Validate(color, nameof(color));

		DocumentUri = documentUri;
		DocumentText = documentText;
		Range = range;
		Color = color;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }

	/// <summary>The span of the text that stands for the color now.</summary>
	public TextRange Range { get; }

	/// <summary>The color to present.</summary>
	public RgbColor Color { get; }
}
