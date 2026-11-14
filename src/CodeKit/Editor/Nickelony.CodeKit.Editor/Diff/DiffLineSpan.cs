using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>A run of whole lines that a diff view paints in one color.</summary>
/// <param name="Lines">
/// The zero-based lines of the editor's document. An empty run marks the point where the other side has lines that this side lacks, so a view draws
/// a thin marker before the line it names.
/// </param>
/// <param name="Kind">The color of the run.</param>
public readonly record struct DiffLineSpan(LineSpan Lines, DiffHighlightKind Kind);
