using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Hover;

/// <summary>Describes a hover request against an immutable document snapshot.</summary>
/// <remarks>
/// Hover requests use a zero-based document offset so they can be constructed directly from editor positions
/// without converting to line and character coordinates.
/// </remarks>
public sealed record HoverRequest
{
	/// <param name="documentUri">The URI of the document the text belongs to. A local provider may ignore it.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <param name="hoveredOffset">The zero-based UTF-16 hovered offset within that snapshot.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="hoveredOffset"/> is negative or greater than the length of <paramref name="documentText"/>.
	/// </exception>
	public HoverRequest(DocumentUri documentUri, string documentText, int hoveredOffset)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		TextOffsetValidation.ValidateOffset(documentText, offset: hoveredOffset, parameterName: nameof(hoveredOffset), offsetDescription: "hovered");

		DocumentUri = documentUri;
		DocumentText = documentText;
		HoveredOffset = hoveredOffset;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current document snapshot text.</summary>
	public string DocumentText { get; }

	/// <summary>The zero-based UTF-16 hovered offset within <see cref="DocumentText"/>.</summary>
	public int HoveredOffset { get; }
}
