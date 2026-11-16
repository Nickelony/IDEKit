using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit;
using Nickelony.CodeKit.Markdown;

namespace Nickelony.CodeKit.Markdown.Avalonia;

/// <summary>Renders supported Markdown content into Avalonia controls.</summary>
/// <remarks>
/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Remarks.EntryPoints']/*"/>
/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Remarks.Interaction']/*"/>
/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Remarks.Failures']/*"/>
/// </remarks>
public static class MarkdownRenderer
{
	/// <summary>
	/// Creates an Avalonia control that renders the given Markdown content, wrapped in a scroll viewer configured
	/// for tooltip hosting.
	/// </summary>
	/// <param name="content">The Markdown content to render.</param>
	/// <param name="theme">The theme to render with, or <see langword="null"/> for the default theme.</param>
	/// <param name="options">The rendering options, or <see langword="null"/> for the default options.</param>
	/// <param name="customHighlightingInstaller">
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Param.HighlightingInstaller']/*"/>
	/// </param>
	/// <returns>A <see cref="ScrollViewer"/> for rendered content, or for the plain-text fallback.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateContent.Remarks.Pipeline']/*"/>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateContent.Remarks.HtmlAndImages']/*"/>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateContent.Remarks.Sizing']/*"/>
	/// </para>
	/// <para>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Remarks.Hyperlinks']/*"/>
	/// </para>
	/// </remarks>
	public static Control CreateContent(
		string content,
		MarkdownRenderTheme? theme = null,
		MarkdownRenderOptions? options = null,
		CodeBlockHighlightingInstaller? customHighlightingInstaller = null
	)
	{
		ArgumentNullException.ThrowIfNull(content);

		theme ??= MarkdownRenderTheme.Default;
		options ??= MarkdownRenderOptions.Default;

		var resources = MarkdownThemeResources.Resolve(theme);

		return MarkdownRenderPipeline.CreateContent<StackPanel, Control>(
			content,
			options,
			emit: model => MarkdownPanelEmitter.Emit(model, resources, options, customHighlightingInstaller),
			createViewer: panel => CreateViewer(panel, theme, options),
			createFallback: text => CreateFallbackContent(text, resources, options)
		);
	}

	/// <summary>Renders the given Markdown content into a standalone block panel.</summary>
	/// <param name="content">The Markdown content to render.</param>
	/// <param name="theme">The theme to render with, or <see langword="null"/> for the default theme.</param>
	/// <param name="options">The rendering options, or <see langword="null"/> for the default options.</param>
	/// <param name="customHighlightingInstaller">
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Param.HighlightingInstaller']/*"/>
	/// </param>
	/// <returns>The rendered block panel.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateContentTree.Remarks.Hosting']/*"/>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateContentTree.Remarks.Failure']/*"/>
	/// </remarks>
	public static Control CreateContentTree(
		string content,
		MarkdownRenderTheme? theme = null,
		MarkdownRenderOptions? options = null,
		CodeBlockHighlightingInstaller? customHighlightingInstaller = null
	)
	{
		ArgumentNullException.ThrowIfNull(content);

		theme ??= MarkdownRenderTheme.Default;
		options ??= MarkdownRenderOptions.Default;

		var resources = MarkdownThemeResources.Resolve(theme);

		return MarkdownRenderPipeline.CreateContentTree(
			content,
			options,
			emit: model => MarkdownPanelEmitter.Emit(model, resources, options, customHighlightingInstaller),
			createEmpty: () => MarkdownPanelEmitter.CreateBasePanel(resources),
			createPlainText: text => MarkdownPanelEmitter.CreatePlainTextPanel(text, resources)
		);
	}

	/// <summary>Creates a plain-text element that renders the given content.</summary>
	/// <param name="content">The text content to render.</param>
	/// <param name="theme">The theme to render with, or <see langword="null"/> for the default theme.</param>
	/// <param name="options">The rendering options, or <see langword="null"/> for the default options.</param>
	/// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreatePlainTextContent.Remarks']/*"/>
	/// </remarks>
	public static ScrollViewer CreatePlainTextContent(string content, MarkdownRenderTheme? theme = null, MarkdownRenderOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(content);

		theme ??= MarkdownRenderTheme.Default;
		options ??= MarkdownRenderOptions.Default;

		var resources = MarkdownThemeResources.Resolve(theme);

		return MarkdownRenderPipeline.CreatePlainTextContent(content, createFallback: text => CreateFallbackContent(text, resources, options));
	}

	/// <summary>Creates a read-only code-block editor with the given language and code.</summary>
	/// <param name="language">The language that resolves syntax highlighting, or <see langword="null"/>.</param>
	/// <param name="code">The code to display.</param>
	/// <param name="theme">The theme to render with, or <see langword="null"/> for the default theme.</param>
	/// <param name="options">The rendering options, or <see langword="null"/> for the default options.</param>
	/// <param name="customHighlightingInstaller">
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Param.HighlightingInstaller']/*"/>
	/// </param>
	/// <returns>The code-block editor.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="code"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateCodeBlockEditor.Remarks.CustomHighlighting']/*"/>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateCodeBlockEditor.Remarks.Resolution']/*"/>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateCodeBlockEditor.Remarks.HeightClamp']/*"/>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateCodeBlockEditor.Remarks.WheelRouting']/*"/>
	/// </remarks>
	public static TextEditor CreateCodeBlockEditor(
		string? language,
		string code,
		MarkdownRenderTheme? theme = null,
		MarkdownRenderOptions? options = null,
		CodeBlockHighlightingInstaller? customHighlightingInstaller = null
	)
	{
		ArgumentNullException.ThrowIfNull(code);

		theme ??= MarkdownRenderTheme.Default;
		options ??= MarkdownRenderOptions.Default;

		return MarkdownCodeBlockFactory.CreateStandaloneEditor(
			language,
			code,
			resources: MarkdownThemeResources.Resolve(theme),
			options,
			customHighlightingInstaller
		);
	}

	private static ScrollViewer CreateViewer(Control content, MarkdownRenderTheme theme, MarkdownRenderOptions options)
	{
		// A viewer that cannot scroll horizontally shows the content at its own width. A panel wider than the viewer would lay every paragraph out at
		// that width and clip it, so the width that the emitter gave for a table is taken back.
		if (!options.AllowScrolling)
			content.ClearValue(Layoutable.WidthProperty);

		var viewer = new ScrollViewer
		{
			Content = content,
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0),
			Padding = new Thickness(0.0),
			Margin = new Thickness(0.0),
			FlowDirection = MarkdownFlowDirectionConversion.ToEngine(theme.FlowDirection),
			VerticalScrollBarVisibility = options.AllowScrolling ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,

			// Content that the emitter gave a fixed width for a table scrolls to its right edge, while any other content wraps at the viewer width.
			HorizontalScrollBarVisibility =
				options.AllowScrolling && !double.IsNaN(content.Width) ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,

			HorizontalAlignment = HorizontalAlignment.Left,
			MaxHeight = theme.MaxHeight,
			MaxWidth = theme.MaxWidth,
			Focusable = options.AllowContentInteraction,
			IsTabStop = options.AllowContentInteraction,
		};

		MarkdownScrollChaining.AttachViewer(viewer, options);

		return viewer;
	}

	private static ScrollViewer CreateFallbackContent(string content, MarkdownThemeResources resources, MarkdownRenderOptions options)
	{
		MarkdownRenderTheme theme = resources.Theme;

		// The scroll viewer constrains the text to the theme width, so the text block itself stays
		// unconstrained and wraps at the width it is given. The horizontal scroll bar must stay
		// disabled: re-enabling it would let the text block claim its full ideal width and stop
		// honoring the theme's maximum width.
		TextBlock textBlock = resources.Apply(
			new TextBlock
			{
				Text = content,
				TextWrapping = TextWrapping.Wrap,
				FontFamily = resources.BodyFontFamily,
				FontSize = theme.BodyFontSize,
			},

			TextBlock.ForegroundProperty,
			MarkdownColorKind.Foreground
		);

		var scrollViewer = new ScrollViewer
		{
			Content = textBlock,
			FlowDirection = MarkdownFlowDirectionConversion.ToEngine(theme.FlowDirection),
			HorizontalAlignment = HorizontalAlignment.Left,
			MaxHeight = theme.MaxHeight,
			MaxWidth = theme.MaxWidth,
			VerticalScrollBarVisibility = options.AllowScrolling ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Focusable = false,
			IsTabStop = false,
		};

		MarkdownScrollChaining.AttachViewer(scrollViewer, options);

		return scrollViewer;
	}
}
