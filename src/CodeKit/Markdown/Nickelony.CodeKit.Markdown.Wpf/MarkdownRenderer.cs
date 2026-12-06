using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Nickelony.CodeKit.Markdown;
using EditorControl = ICSharpCode.AvalonEdit.TextEditor;

namespace Nickelony.CodeKit.Markdown.Wpf;

/// <summary>Renders supported Markdown content into WPF elements.</summary>
/// <remarks>
/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Remarks.EntryPoints']/*"/>
/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Remarks.Interaction']/*"/>
/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Remarks.Failures']/*"/>
/// </remarks>
public static class MarkdownRenderer
{
	/// <summary>Creates a WPF element that renders the given Markdown content.</summary>
	/// <param name="markdown">The Markdown content to render.</param>
	/// <param name="theme">The theme to render with, or <see langword="null"/> for the default theme.</param>
	/// <param name="options">The rendering options, or <see langword="null"/> for the default options.</param>
	/// <param name="customHighlightingInstaller">
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Param.HighlightingInstaller']/*"/>
	/// </param>
	/// <returns>
	/// A <see cref="FlowDocumentScrollViewer"/> for rendered content, or a <see cref="ScrollViewer"/>
	/// for the plain-text fallback. The common base, <see cref="FrameworkElement"/>, is the contract.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="markdown"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateContent.Remarks.Pipeline']/*"/>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateContent.Remarks.HtmlAndImages']/*"/>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateContent.Remarks.Sizing']/*"/>
	/// </para>
	/// <para>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Remarks.Links']/*"/> The
	/// ambient navigation request is suppressed so an enclosing <see cref="System.Windows.Navigation.NavigationService"/> cannot activate the link
	/// a second time.
	/// </para>
	/// </remarks>
	public static FrameworkElement CreateContent(
		string markdown,
		MarkdownRenderTheme? theme = null,
		MarkdownRenderOptions? options = null,
		CodeBlockHighlightingInstaller? customHighlightingInstaller = null
	)
	{
		ArgumentNullException.ThrowIfNull(markdown);

		theme ??= MarkdownRenderTheme.Default;
		options ??= MarkdownRenderOptions.Default;

		var resources = MarkdownThemeResources.Resolve(theme);

		return MarkdownRenderPipeline.CreateContent<FlowDocument, FrameworkElement>(
			markdown,
			options,
			emit: model => MarkdownFlowDocumentEmitter.Emit(model, resources, options, customHighlightingInstaller),
			createViewer: document => CreateViewer(document, theme, options),
			createPlainText: text => CreatePlainTextViewer(text, resources, options)
		);
	}

	/// <summary>Renders the given Markdown content into a standalone <see cref="FlowDocument"/>.</summary>
	/// <param name="markdown">The Markdown content to render.</param>
	/// <param name="theme">The theme to render with, or <see langword="null"/> for the default theme.</param>
	/// <param name="options">The rendering options, or <see langword="null"/> for the default options.</param>
	/// <param name="customHighlightingInstaller">
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.Param.HighlightingInstaller']/*"/>
	/// </param>
	/// <returns>The rendered document.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="markdown"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateContentTree.Remarks.Hosting']/*"/>
	/// <para>
	/// The document keeps WPF's default single-column layout metrics, which the viewer from <see cref="CreateContent"/> renders
	/// as one continuously flowing column. Code blocks are atomic block-level elements, so a code block taller than a page or column cannot split
	/// across a page or column break.
	/// </para>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreateContentTree.Remarks.Failure']/*"/>
	/// </remarks>
	public static FlowDocument CreateContentTree(
		string markdown,
		MarkdownRenderTheme? theme = null,
		MarkdownRenderOptions? options = null,
		CodeBlockHighlightingInstaller? customHighlightingInstaller = null
	)
	{
		ArgumentNullException.ThrowIfNull(markdown);

		theme ??= MarkdownRenderTheme.Default;
		options ??= MarkdownRenderOptions.Default;

		var resources = MarkdownThemeResources.Resolve(theme);

		return MarkdownRenderPipeline.CreateContentTree(
			markdown,
			options,
			emit: model => MarkdownFlowDocumentEmitter.Emit(model, resources, options, customHighlightingInstaller),
			createEmpty: () => MarkdownFlowDocumentEmitter.CreateBaseDocument(resources),
			createPlainText: text => MarkdownFlowDocumentEmitter.CreatePlainTextDocument(text, resources)
		);
	}

	/// <summary>Creates a plain-text element that renders the given content.</summary>
	/// <param name="text">The text content to render.</param>
	/// <param name="theme">The theme to render with, or <see langword="null"/> for the default theme.</param>
	/// <param name="options">The rendering options, or <see langword="null"/> for the default options.</param>
	/// <returns>A <see cref="ScrollViewer"/> containing the rendered text.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <include file="../../../../shared/docs/MarkdownRenderer.xml" path="doc/members/member[@name='MarkdownRenderer.CreatePlainTextContent.Remarks']/*"/>
	/// </remarks>
	public static ScrollViewer CreatePlainTextContent(string text, MarkdownRenderTheme? theme = null, MarkdownRenderOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(text);

		theme ??= MarkdownRenderTheme.Default;
		options ??= MarkdownRenderOptions.Default;

		var resources = MarkdownThemeResources.Resolve(theme);

		return MarkdownRenderPipeline.CreatePlainTextContent(text, createPlainText: text => CreatePlainTextViewer(text, resources, options));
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
	public static EditorControl CreateCodeBlockEditor(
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

	private static ContentSizedFlowDocumentScrollViewer CreateViewer(FlowDocument document, MarkdownRenderTheme theme, MarkdownRenderOptions options)
	{
		// A viewer that cannot scroll horizontally shows the document at its own width. A page wider than the viewer would lay every paragraph out at
		// that width and clip it, so the widening that the emitter gave for a table is taken back.
		if (!options.AllowScrolling)
			document.MinPageWidth = 0.0;

		var viewer = new ContentSizedFlowDocumentScrollViewer
		{
			Document = document,
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0),
			Padding = new Thickness(0.0),
			Margin = new Thickness(0.0),
			FlowDirection = MarkdownFlowDirectionConversion.ToEngine(theme.FlowDirection),
			IsToolBarVisible = false,
			VerticalScrollBarVisibility = options.AllowScrolling ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,

			// A document that the emitter widened for a table scrolls to its right edge, while any other document wraps at the viewer width.
			HorizontalScrollBarVisibility =
				options.AllowScrolling && document.MinPageWidth > 0.0 ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,

			HorizontalAlignment = HorizontalAlignment.Left,
			IsSelectionEnabled = options.AllowContentInteraction,
			Focusable = options.AllowContentInteraction,
			IsTabStop = options.AllowContentInteraction,
			MaxHeight = theme.MaxHeight,
			MaxWidth = theme.MaxWidth,
		};

		MarkdownScrollChaining.AttachViewer(viewer, options);

		return viewer;
	}

	private static ScrollViewer CreatePlainTextViewer(string text, MarkdownThemeResources resources, MarkdownRenderOptions options)
	{
		MarkdownRenderTheme theme = resources.Theme;

		// The scroll viewer constrains the text to the theme width, so the text block itself stays
		// unconstrained and wraps at the width it is given. The horizontal scroll bar must stay
		// disabled: re-enabling it would let the text block claim its full ideal width and stop
		// honoring the theme's maximum width.
		TextBlock textBlock = resources.Apply(
			new TextBlock
			{
				Text = text,
				TextWrapping = TextWrapping.Wrap,
				FlowDirection = MarkdownFlowDirectionConversion.ToEngine(theme.FlowDirection),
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
