using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.DocumentColors;

/// <summary>Identifies a piece of text that stands for a color, such as a hexadecimal literal.</summary>
/// <param name="Range">
/// The span of the text in the text of the request, whose offsets are zero-based UTF-16 code units.
/// </param>
/// <param name="Color">The color the text stands for.</param>
public readonly record struct DocumentColor(TextRange Range, RgbaColor Color);
