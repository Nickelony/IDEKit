using Nickelony.CodeKit.Editor.Diff;
#if AVALONIA

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIA

/// <summary>Lines that the document does not hold, drawn as one block next to a line of the document.</summary>
/// <param name="LineIndex">
/// The zero-based index of the line of the document that the block stands above, or below when <paramref name="IsBelow"/>
/// is set.
/// </param>
/// <param name="IsBelow">Whether the block follows the line, as it does for a change at the end of the document.</param>
/// <param name="Lines">The text of the rows.</param>
/// <param name="Kind">
/// Whether the rows are lines that the change adds or lines that it removes, which decides their tint.
/// </param>
internal sealed record ReviewBlock(int LineIndex, bool IsBelow, IReadOnlyList<string> Lines, DiffHighlightKind Kind);
