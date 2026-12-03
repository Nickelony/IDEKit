namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>One line of an <see cref="InlineDiffDocument"/> and the lines of the two texts that it shows.</summary>
/// <param name="Kind">Where the line came from.</param>
/// <param name="OriginalLineIndex">The zero-based line of the original text, or -1 for an added line.</param>
/// <param name="ModifiedLineIndex">The zero-based line of the modified text, or -1 for a removed line.</param>
public readonly record struct InlineDiffLine(InlineDiffLineKind Kind, int OriginalLineIndex, int ModifiedLineIndex);
