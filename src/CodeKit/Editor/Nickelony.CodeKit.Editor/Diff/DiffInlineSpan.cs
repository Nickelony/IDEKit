using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>
/// A run of characters inside a changed line that a diff view paints in a stronger color than the line.
/// </summary>
/// <param name="Range">The offsets of the run in the text of the editor's document.</param>
/// <param name="Kind">The color of the run.</param>
public readonly record struct DiffInlineSpan(TextRange Range, DiffHighlightKind Kind);
