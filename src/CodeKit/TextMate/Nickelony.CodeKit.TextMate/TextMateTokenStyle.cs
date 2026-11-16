using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.TextMate;

/// <summary>
/// The resolved style of a TextMate token: a foreground color and its font traits, independent of any UI toolkit.
/// </summary>
/// <remarks>
/// The foreground is <see langword="null"/> when no rule or theme default sets one. An editor binding converts
/// the style to the toolkit's own brush, typeface, and text decorations before it paints.
/// </remarks>
public readonly record struct TextMateTokenStyle(ArgbColor? Foreground, bool IsBold, bool IsItalic, bool IsUnderline, bool IsStrikethrough)
{
	/// <summary>A style that requests no formatting.</summary>
	public static TextMateTokenStyle Empty { get; } =
		new(Foreground: null, IsBold: false, IsItalic: false, IsUnderline: false, IsStrikethrough: false);

	/// <summary>Indicates whether the style requests any formatting.</summary>
	public bool HasFormatting => Foreground is not null || IsBold || IsItalic || IsUnderline || IsStrikethrough;
}
