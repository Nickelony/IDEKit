namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Where the root dictionary of an XML property list and its entries lie in the text.</summary>
/// <param name="Entries">The key of each entry, and the span of its value element.</param>
/// <param name="RootOpenStart">The index of the <c>&lt;</c> of the root <c>dict</c> tag.</param>
/// <param name="RootOpenEnd">The index behind the <c>&gt;</c> of the root <c>dict</c> tag.</param>
/// <param name="RootCloseStart">
/// The index of the <c>&lt;</c> of the closing root tag, or -1 when the root is the empty tag <c>&lt;dict/&gt;</c>.
/// </param>
/// <param name="Indent">The whitespace that starts the lines of the entries.</param>
internal sealed record InfoPlistScan(
	List<(string Key, int ValueStart, int ValueEnd)> Entries,
	int RootOpenStart,
	int RootOpenEnd,
	int RootCloseStart,
	string Indent
)
{
	/// <summary>Whether the root dictionary is the empty tag <c>&lt;dict/&gt;</c>, which has no closing tag.</summary>
	internal bool RootIsEmpty => RootCloseStart < 0;
}
