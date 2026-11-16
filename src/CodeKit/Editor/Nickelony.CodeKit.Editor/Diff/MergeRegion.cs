using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>The part of a merge view's result text that one conflict occupies, and how the conflict stands.</summary>
/// <param name="SegmentIndex">The <see cref="Nickelony.Toolkit.TextDiff.MergeSegment.Index"/> of the conflict.</param>
/// <param name="Range">
/// The offsets of the conflict's lines in the result text; empty when the conflict was settled with no lines.
/// </param>
/// <param name="State">How the conflict stands.</param>
public readonly record struct MergeRegion(int SegmentIndex, TextRange Range, MergeConflictState State);
