#if AVALONIA

namespace Nickelony.CodeKit.Markdown.Avalonia;

#else

namespace Nickelony.CodeKit.Markdown.Wpf;

#endif

/// <summary>The kinds of color that a Markdown render takes from a theme key when its theme sets no color.</summary>
/// <remarks>
/// The enum can grow as the renderer gains another themed color, so a host that switches over it keeps a default branch.
/// </remarks>
public enum MarkdownColorKind
{
	/// <summary>The text of a paragraph, a heading, a list and code.</summary>
	Foreground,

	/// <summary>The text of a link.</summary>
	LinkForeground,

	/// <summary>The border of a quote, a table, a thematic break, a code block and inline code.</summary>
	BorderBrush,

	/// <summary>The background of a code block and of inline code.</summary>
	CodeBackground,

	/// <summary>The text that reads as secondary, such as the placeholder of an image.</summary>
	MutedForeground,
}
