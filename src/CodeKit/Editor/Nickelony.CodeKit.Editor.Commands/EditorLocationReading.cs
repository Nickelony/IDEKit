using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>
/// What the commands that move the caret or the selection answer: the document and where the caret or the selection
/// is now.
/// </summary>
/// <param name="Path">The local path of the document, or its URI when it is not a file.</param>
/// <param name="Range">The zero-based range; an empty range is the caret, and the end of a range is exclusive.</param>
internal sealed record EditorLocationReading(string Path, TextPositionRange Range);
