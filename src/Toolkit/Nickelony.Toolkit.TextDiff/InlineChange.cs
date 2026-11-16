namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// One changed word or character run inside a hunk: the text it replaces and the text that replaces it.
/// </summary>
/// <param name="Original">The run in the original text; empty for an insertion.</param>
/// <param name="Modified">The run in the modified text; empty for a deletion.</param>
/// <remarks>
/// Both spans are offsets into the whole text of their side, and a run may cross a line terminator.
/// </remarks>
public readonly record struct InlineChange(CharacterSpan Original, CharacterSpan Modified);
