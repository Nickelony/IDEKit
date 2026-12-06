namespace Nickelony.Toolkit.TextFiles;

/// <summary>Selects which characters a scan counts as the end of a line.</summary>
/// <remarks>
/// An editor and most servers end a line at LF, CRLF and a lone CR. A server whose text model also ends
/// a line at the Unicode line and paragraph separators, such as Roslyn's, counts positions differently, so a line map
/// that converts that server's positions is built in the mode the server counts.
/// The enum can grow as another text model counts another set of line ends, and an existing value keeps its meaning.
/// </remarks>
public enum LineTerminatorMode
{
	/// <summary>LF, CRLF and a lone CR end a line.</summary>
	Standard = 0,

	/// <summary>
	/// LF, CRLF, a lone CR, the next line character (U+0085), the line separator (U+2028)
	/// and the paragraph separator (U+2029) end a line.
	/// </summary>
	Unicode = 1,
}
