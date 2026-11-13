#if AVALONIAEDIT

namespace Nickelony.CodeKit.Markdown.Avalonia;

#else

namespace Nickelony.CodeKit.Markdown.Wpf;

#endif

/// <summary>The kinds of color that a Markdown render takes from a theme key when its theme sets no color.</summary>
internal enum MarkdownColorKind
{
	/// <summary>The text of a paragraph, a heading, a list and code.</summary>
	Foreground,

	/// <summary>The surface that the code background and the border are derived from, which the transcript paints as a background.</summary>
	SurfaceBackground,

	/// <summary>The text of a link.</summary>
	LinkForeground,

	/// <summary>The border of a quote, a table, a thematic break, a code block and inline code.</summary>
	Border,

	/// <summary>The background of a code block and of inline code.</summary>
	CodeBackground,

	/// <summary>The text that reads as secondary, such as the placeholder of an image.</summary>
	MutedForeground,
}
