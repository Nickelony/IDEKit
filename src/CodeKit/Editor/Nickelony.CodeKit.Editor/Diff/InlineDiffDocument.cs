namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>
/// The text of an inline diff: the lines of the modified text, with the removed lines of the original text shown
/// above the lines that replace them.
/// </summary>
/// <param name="Text">
/// The unified text. Each line of <paramref name="Lines"/> is one line of it, and every line but the last ends
/// with a line terminator.
/// </param>
/// <param name="Lines">The origin of each line of <paramref name="Text"/>, in order.</param>
/// <param name="Highlights">The runs to paint, in the lines and offsets of <paramref name="Text"/>.</param>
public sealed record InlineDiffDocument(string Text, IReadOnlyList<InlineDiffLine> Lines, DiffHighlightMap Highlights);
