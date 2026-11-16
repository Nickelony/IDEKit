using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.LanguageFeatures.DocumentColors;

/// <summary>Identifies a piece of text that stands for a color, such as a hexadecimal literal.</summary>
public readonly record struct DocumentColor
{
	private readonly RgbColor _color;

	/// <param name="range">
	/// The span of the text in the text of the request, whose offsets are zero-based UTF-16 code units.
	/// </param>
	/// <param name="color">The color the text stands for, each channel between 0 and 1.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="color"/> has a channel that is not a number between 0 and 1.
	/// </exception>
	public DocumentColor(TextRange range, RgbColor color)
	{
		Range = range;
		_color = DocumentColorValidation.Validate(color, nameof(color));
	}

	/// <summary>
	/// The span of the text in the text of the request, whose offsets are zero-based UTF-16 code units.
	/// </summary>
	public TextRange Range { get; init; }

	/// <summary>The color the text stands for, each channel between 0 and 1.</summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value has a channel that is not a number between 0 and 1.
	/// </exception>
	public RgbColor Color
	{
		get => _color;
		init => _color = DocumentColorValidation.Validate(value, nameof(value));
	}
}
