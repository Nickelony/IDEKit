#if AVALONIAEDIT
using ResourceKey = string;
#else
using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Markdown.Avalonia;

#else

namespace Nickelony.CodeKit.Markdown.Wpf;

#endif // AVALONIAEDIT

/// <summary>The resource keys of the Markdown theme, and the addresses of the theme files.</summary>
/// <remarks>
/// <para>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named exactly as its key string.
/// A theme file and the code both refer to a key through this class, so a host overrides one without spelling it.
/// </para>
/// <para>
/// A render whose <c>MarkdownRenderTheme</c> sets no color writes a reference to these keys, so the content follows the theme variant of the element
/// that shows it and needs no render. A color the theme sets is an explicit override that no key reaches.
/// </para>
/// </remarks>
public static class MarkdownResourceKeys
{
	/// <summary>The color of the text of paragraphs, headings, lists and code.</summary>
	public static ResourceKey MarkdownRendererForeground { get; } = Create(typeof(MarkdownRenderer), nameof(MarkdownRendererForeground));

	/// <summary>The surface that the code background and the border derive from, which a transcript paints behind a system message.</summary>
	public static ResourceKey MarkdownRendererSurfaceBackground { get; } = Create(typeof(MarkdownRenderer), nameof(MarkdownRendererSurfaceBackground));

	/// <summary>The color of the text of a link.</summary>
	public static ResourceKey MarkdownRendererLinkForeground { get; } = Create(typeof(MarkdownRenderer), nameof(MarkdownRendererLinkForeground));

	/// <summary>The color of the border of a quote, a table, a thematic break, a code block and inline code.</summary>
	public static ResourceKey MarkdownRendererBorderBrush { get; } = Create(typeof(MarkdownRenderer), nameof(MarkdownRendererBorderBrush));

	/// <summary>The background of a code block and of inline code.</summary>
	public static ResourceKey MarkdownRendererCodeBackground { get; } = Create(typeof(MarkdownRenderer), nameof(MarkdownRendererCodeBackground));

	/// <summary>The color of the text that reads as secondary, such as the placeholder of an image.</summary>
	public static ResourceKey MarkdownRendererMutedForeground { get; } = Create(typeof(MarkdownRenderer), nameof(MarkdownRendererMutedForeground));

	/// <summary>The background of the chat transcript view, which shows behind the messages.</summary>
	public static ResourceKey ChatTranscriptViewBackground { get; } = Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewBackground));

	/// <summary>The border brush of the frame of a message.</summary>
	public static ResourceKey ChatTranscriptViewMessageBorderBrush { get; } = Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewMessageBorderBrush));

	/// <summary>The background of the frame of a message that the person wrote.</summary>
	public static ResourceKey ChatTranscriptViewMessageBackgroundUser { get; } = Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewMessageBackgroundUser));

	/// <summary>The background of the frame of a notice that the system wrote.</summary>
	public static ResourceKey ChatTranscriptViewMessageBackgroundSystem { get; } = Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewMessageBackgroundSystem));

	/// <summary>The thickness of the border of the frame of a message.</summary>
	public static ResourceKey ChatTranscriptViewMessageBorderThickness { get; } = Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewMessageBorderThickness));

	/// <summary>The space between the border of the frame of a message and its content.</summary>
	public static ResourceKey ChatTranscriptViewMessagePadding { get; } = Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewMessagePadding));

	/// <summary>The corner radius of the frame of a message.</summary>
	public static ResourceKey ChatTranscriptViewMessageCornerRadius { get; } = Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewMessageCornerRadius));

#if AVALONIAEDIT
	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.CodeKit.Markdown.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go back from Dark.</summary>
	public static Uri LightThemeUri { get; } = new("pack://application:,,,/Nickelony.CodeKit.Markdown.Wpf;component/Themes/Light.xaml");

	/// <summary>The address of the Dark theme dictionary, which a WPF host merges into its application resources for a dark look.</summary>
	public static Uri DarkThemeUri { get; } = new("pack://application:,,,/Nickelony.CodeKit.Markdown.Wpf;component/Themes/Dark.xaml");
#endif // AVALONIAEDIT

	/// <summary>The key of the color of a kind, which the render refers to while its theme sets no color of that kind.</summary>
	internal static ResourceKey KeyOf(MarkdownColorKind kind)
	{
		return kind switch
		{
			MarkdownColorKind.Foreground => MarkdownRendererForeground,
			MarkdownColorKind.SurfaceBackground => MarkdownRendererSurfaceBackground,
			MarkdownColorKind.LinkForeground => MarkdownRendererLinkForeground,
			MarkdownColorKind.Border => MarkdownRendererBorderBrush,
			MarkdownColorKind.CodeBackground => MarkdownRendererCodeBackground,
			MarkdownColorKind.MutedForeground => MarkdownRendererMutedForeground,
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind is not a color of the Markdown theme."),
		};
	}

	// A key starts with the name of its owner, so the owner of a key can be read from the key itself.
	private static ResourceKey Create(Type owner, string id)
	{
		if (!id.StartsWith(owner.Name, StringComparison.Ordinal))
			throw new ArgumentException($"The key '{id}' does not start with the name of its owner '{owner.Name}'.", nameof(id));

#if AVALONIAEDIT
		return id;
#else
		return new ComponentResourceKey(owner, id);
#endif // AVALONIAEDIT
	}
}
