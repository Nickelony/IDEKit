namespace Nickelony.Toolkit.FileSearch;

/// <summary>The replacement of one match, in the line and character positions of a text.</summary>
/// <param name="Line">The zero-based line the replaced range starts on.</param>
/// <param name="Character">The zero-based UTF-16 offset within that line.</param>
/// <param name="EndLine">The zero-based line the replaced range ends on.</param>
/// <param name="EndCharacter">
/// The zero-based UTF-16 offset within <paramref name="EndLine"/> of the first character after the range.
/// </param>
/// <param name="NewText">The text that replaces the range.</param>
public readonly record struct FileSearchEdit(int Line, int Character, int EndLine, int EndCharacter, string NewText);
