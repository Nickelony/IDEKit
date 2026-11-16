namespace Nickelony.Toolkit.FileSearch;

/// <summary>One occurrence of the pattern in a file, with the line it starts on for a result list.</summary>
/// <param name="Offset">The zero-based UTF-16 offset of the match in the text.</param>
/// <param name="Length">The number of UTF-16 code units the match covers; never zero.</param>
/// <param name="Line">The zero-based line the match starts on.</param>
/// <param name="Character">The zero-based UTF-16 offset of the match within that line.</param>
/// <param name="EndLine">
/// The zero-based line the match ends on, which differs from <paramref name="Line"/> for a match that spans lines.
/// </param>
/// <param name="EndCharacter">
/// The zero-based UTF-16 offset within <paramref name="EndLine"/> of the first character after the match.
/// </param>
/// <param name="Preview">
/// The text of the line the match starts on, cut to a window around the match when the line is long.
/// </param>
/// <param name="PreviewMatchStart">The offset of the match within <paramref name="Preview"/>.</param>
/// <param name="PreviewMatchLength">
/// The length of the match within <paramref name="Preview"/>, which stops at the end of the preview for a match
/// that spans lines.
/// </param>
public readonly record struct FileSearchMatch(
	int Offset,
	int Length,
	int Line,
	int Character,
	int EndLine,
	int EndCharacter,
	string Preview,
	int PreviewMatchStart,
	int PreviewMatchLength
);
