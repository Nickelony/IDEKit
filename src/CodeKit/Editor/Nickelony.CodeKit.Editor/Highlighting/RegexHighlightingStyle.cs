using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.Editor.Highlighting;

/// <summary>
/// Defines the color and font styles for text matched by a <see cref="RegexHighlightingRule"/> or highlighted
/// by a <see cref="RegexHighlightingSpan"/>.
/// </summary>
/// <remarks>
/// A <see langword="null"/> foreground leaves it unset so the editor's theme color is used; a host that holds
/// a hexadecimal string parses it with <see cref="ArgbColor.TryParse(string?, out ArgbColor)"/>. Bold and italic apply
/// only when requested, so an unset font style keeps the inherited one.
/// </remarks>
public sealed record RegexHighlightingStyle(ArgbColor? Foreground = null, bool IsBold = false, bool IsItalic = false);
