using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Markdown;
using Nickelony.CodeKit.Markdown.Model;
using Nickelony.CodeKit.Markdown.Planning;
using Nickelony.CodeKit.Text.Validation;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;
using EditorControl = AvaloniaEdit.TextEditor;

namespace Nickelony.CodeKit.Markdown.Avalonia;

#else
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using EditorControl = ICSharpCode.AvalonEdit.TextEditor;

namespace Nickelony.CodeKit.Markdown.Wpf;

#endif // AVALONIA

/// <summary>
/// Creates the read-only code-block editors used by <see cref="MarkdownRenderer"/> and wraps them in their bordered
/// host element.
/// </summary>
/// <remarks>
/// Members create and touch toolkit elements, so they must run on the UI thread
/// that owns those elements; the editors take focus only as <see cref="MarkdownRenderOptions.CodeBlockFocus"/> says,
/// and mouse selection and drag-and-drop follow <see cref="MarkdownRenderOptions.AllowCodeBlockSelection"/>.
/// Language resolution follows <see cref="MarkdownRenderer.CreateCodeBlockEditor"/>, and the factory
/// measures with the editor's own text view so tabs and word-wrap indentation count: the block is clamped
/// to <see cref="MarkdownRenderTheme.MaxVisibleCodeBlockLines"/>.
/// </remarks>
internal static partial class MarkdownCodeBlockFactory
{
	// Extra height added to the measured code text so the final line's descenders are not clipped, and
	// the minimum height that keeps a single short line from touching the border.
	private const double CodeBlockMeasuredHeightTolerance = 2.0;
	private const double CodeBlockMinimumHeightTolerance = 4.0;

	// The shared resolver owns the resolution order; this catalog adapts the engine's highlighting
	// manager to it.
	private static readonly IMarkdownHighlightingCatalog<IHighlightingDefinition> s_highlightingCatalog = new HighlightingCatalog();

	[LoggerMessage(
		EventId = 2002,
		EventName = "UnresolvedCodeBlockLanguage",
		Level = LogLevel.Debug,
		Message = "No syntax highlighting definition was found for code-block language '{Language}'."
	)]
	private static partial void LogUnresolvedCodeBlockLanguage(ILogger logger, string language);

	/// <summary>Creates a read-only code-block editor.</summary>
	/// <param name="codeBlock">The code block to display; its language resolves syntax highlighting.</param>
	/// <param name="resources">The resolved theme resources to render with.</param>
	/// <param name="options">The rendering options.</param>
	/// <param name="customHighlightingInstaller">
	/// The callback that can claim the block's highlighting, or <see langword="null"/> for none.
	/// </param>
	internal static EditorControl CreateEditor(
		MarkdownCodeBlock codeBlock,
		MarkdownThemeResources resources,
		MarkdownRenderOptions options,
		CodeBlockHighlightingInstaller? customHighlightingInstaller
	)
	{
		var editor = new EditorControl
		{
			Text = codeBlock.NormalizedCode,
			IsReadOnly = true,
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0),
			Margin = new Thickness(0.0),
			Padding = new Thickness(0.0),
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			FlowDirection = MarkdownFlowDirectionConversion.ToEngine(resources.Theme.FlowDirection),
			FontFamily = resources.CodeFontFamily,
			FontSize = resources.Theme.CodeFontSize,
			ShowLineNumbers = false,
			WordWrap = true,
			Focusable = options.CodeBlockFocus != MarkdownCodeBlockFocusMode.None,
			IsTabStop = options.CodeBlockFocus == MarkdownCodeBlockFocusMode.TabStop,
		};

		resources.Apply(editor, EditorControl.ForegroundProperty, MarkdownColorKind.Foreground);

		editor.Options.EnableHyperlinks = false;
		editor.Options.EnableEmailHyperlinks = false;
		editor.Options.EnableTextDragDrop = options.AllowCodeBlockSelection;
		editor.TextArea.Margin = new Thickness(0.0);
		editor.TextArea.Focusable = options.CodeBlockFocus != MarkdownCodeBlockFocusMode.None;
		editor.TextArea.IsTabStop = options.CodeBlockFocus == MarkdownCodeBlockFocusMode.TabStop;

		// The editor selects text with the mouse even when it cannot take focus, so the passive contract
		// has to suppress the press that starts a selection; marking it handled also prevents the
		// drag-and-drop an existing selection could initiate. A press on the block's own scroll bar is
		// exempt so an overflowing block stays scrollable.
		if (!options.AllowCodeBlockSelection)
			SuppressPassiveSelection(editor);

		string? language = codeBlock.Language;

		// Code-block editors are passive; let the host provide highlighting before trying built-in resolution.
		if (customHighlightingInstaller?.Invoke(editor, language) is not true)
		{
			editor.SyntaxHighlighting = MarkdownHighlightingResolver.Resolve(language, options.HighlightingAliases, s_highlightingCatalog);

			if (editor.SyntaxHighlighting is null && !string.IsNullOrWhiteSpace(language) && options.Logger is { } logger)
				LogUnresolvedCodeBlockLanguage(logger, language.Trim());
		}

		return editor;
	}

	/// <summary>
	/// Creates a read-only code-block editor that follows the scrolling and wheel policy of an embedded block.
	/// </summary>
	/// <param name="language">The language that resolves syntax highlighting, or <see langword="null"/>.</param>
	/// <param name="code">The code to display.</param>
	/// <param name="resources">The resolved theme resources to render with.</param>
	/// <param name="options">The rendering options.</param>
	/// <param name="customHighlightingInstaller">
	/// The callback that can claim the block's highlighting, or <see langword="null"/> for none.
	/// </param>
	internal static EditorControl CreateStandaloneEditor(
		string? language,
		string code,
		MarkdownThemeResources resources,
		MarkdownRenderOptions options,
		CodeBlockHighlightingInstaller? customHighlightingInstaller
	)
	{
		EditorControl editor = CreateEditor(codeBlock: new MarkdownCodeBlock(language, code), resources, options, customHighlightingInstaller);

		// A standalone editor follows the scrolling policy like an embedded block, so AllowScrolling = false
		// cannot leave a scroll bar the embedded block would have suppressed.
		editor.VerticalScrollBarVisibility = options.AllowScrolling ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;

		// A standalone editor scrolls itself and forwards an unconsumable wheel to an enclosing host scroller, exactly like an
		// embedded block; without this the host would have to attach the wheel routing itself.
		MarkdownScrollChaining.AttachCodeBlock(editor, options);

		return editor;
	}

	/// <summary>
	/// Creates the bordered host element for a code block, including the measured editor height, the theme spacing
	/// and flow direction, and the scroll-bar and wheel-chaining behavior configured through the options.
	/// </summary>
	/// <param name="plan">
	/// The code block plan: the block to display, whose language resolves syntax highlighting, and the surface metrics.
	/// </param>
	/// <param name="resources">The resolved theme resources to render with.</param>
	/// <param name="options">The rendering options.</param>
	/// <param name="customHighlightingInstaller">
	/// The callback that can claim the block's highlighting, or <see langword="null"/> for none.
	/// </param>
	internal static Border CreateCodeBlockElement(
		MarkdownCodeBlockPlan plan,
		MarkdownThemeResources resources,
		MarkdownRenderOptions options,
		CodeBlockHighlightingInstaller? customHighlightingInstaller
	)
	{
		EditorControl editor = CreateEditor(codeBlock: plan.Block, resources, options, customHighlightingInstaller);

		// The plan's wrap width is the border's own content width. The width is measured without reserving
		// space for the vertical scroll bar that appears when the measured content overflows: the block
		// scrolls in that case, so wrapped lines stay reachable and the drift is accepted.
		(double maxVisibleHeight, double measuredHeight) = MeasureCodeBlock(editor, resources.Theme.MaxVisibleCodeBlockLines, plan.WrapWidth);

		// The block is clamped to the visible-line limit; below the limit the editor keeps an automatic
		// height so the layout that hosts it reports the exact height for the width it is given. The
		// scroll bar is shown only when scrolling is allowed and the content actually overflows, which
		// the editor's own scroll viewer decides.
		editor.MaxHeight = maxVisibleHeight;

		if (measuredHeight > maxVisibleHeight)
			editor.Height = maxVisibleHeight;

		editor.VerticalScrollBarVisibility = options.AllowScrolling ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;

		MarkdownScrollChaining.AttachCodeBlock(editor, options);

		var frame = new Border
		{
			BorderThickness = MarkdownThicknessConversion.ToEngine(plan.BorderThickness),
			CornerRadius = new CornerRadius(plan.CornerRadius),
			Padding = MarkdownThicknessConversion.ToEngine(plan.Padding),
			Margin = MarkdownThicknessConversion.ToEngine(plan.Margin),
			FlowDirection = MarkdownFlowDirectionConversion.ToEngine(resources.Theme.FlowDirection),
			MaxWidth = plan.MaxWidth,
			Child = editor,
		};

		resources.Apply(frame, Border.BackgroundProperty, MarkdownColorKind.CodeBackground);

		return resources.Apply(frame, Border.BorderBrushProperty, MarkdownColorKind.Border);
	}

	/// <summary>
	/// Measures the height that clamps a code block to its visible lines and the height that its text needs
	/// at the wrap width.
	/// </summary>
	/// <param name="editor">The editor whose text view is measured.</param>
	/// <param name="maxVisibleLines">The number of lines the block shows before it scrolls.</param>
	/// <param name="wrapWidth">The width the text wraps at.</param>
	/// <returns>The clamp height and the measured text height, in device-independent units.</returns>
	/// <remarks>
	/// The text view of an editor that no window shows yet may not follow the editor's font, so it carries that font
	/// for the measure and reports the line height and the extent of the shown editor. Afterward the text view holds
	/// the local font values it held before.
	/// </remarks>
	internal static (double MaxVisibleHeight, double MeasuredHeight) MeasureCodeBlock(EditorControl editor, int maxVisibleLines, double wrapWidth)
	{
		object[] previousFont = ApplyEditorFontToTextView(editor);

		try
		{
			double lineHeight = GetEditorLineHeight(editor);

			double maxVisibleHeight = Math.Max(
				lineHeight + CodeBlockMinimumHeightTolerance,
				Math.Ceiling(maxVisibleLines * lineHeight) + CodeBlockMeasuredHeightTolerance
			);

			double measuredHeight = Math.Max(lineHeight + CodeBlockMinimumHeightTolerance, MeasureEditorHeight(editor, wrapWidth, maxVisibleHeight));

			return (maxVisibleHeight, measuredHeight);
		}
		finally
		{
			RestoreTextViewFont(editor, previousFont);
		}
	}

	/// <summary>
	/// Gives the text view of an editor the editor's font where the text view does not follow it yet.
	/// </summary>
	/// <param name="editor">The editor whose font the text view takes.</param>
	/// <returns>The local font values that the text view held, for <see cref="RestoreTextViewFont"/>.</returns>
	private static partial object[] ApplyEditorFontToTextView(EditorControl editor);

	/// <summary>
	/// Puts back the local font values that the text view held before <see cref="ApplyEditorFontToTextView"/>,
	/// so it follows the editor's font again unless it held a font of its own.
	/// </summary>
	/// <param name="editor">The editor whose text view is released.</param>
	/// <param name="previous">The values that <see cref="ApplyEditorFontToTextView"/> returned.</param>
	private static partial void RestoreTextViewFont(EditorControl editor, object[] previous);

	private static double GetEditorLineHeight(EditorControl editor) => GetEditorLineHeight(editor, editor.TextArea.TextView.DefaultLineHeight);

	/// <summary>
	/// Rounds the line height that the text view reports up to a whole number, or measures the editor's font
	/// when the view reports none.
	/// </summary>
	/// <param name="editor">The editor whose font the fallback measures.</param>
	/// <param name="reportedLineHeight">The default line height of the editor's text view.</param>
	/// <returns>The height of one text line in device-independent units, at least 1.</returns>
	internal static double GetEditorLineHeight(EditorControl editor, double reportedLineHeight) =>
		NumericValidation.IsFinitePositive(reportedLineHeight) ? Math.Ceiling(reportedLineHeight) : GetFallbackLineHeight(editor);

	private static double MeasureEditorHeight(EditorControl editor, double width, double maxHeight)
	{
		// The editor itself cannot be measured before it is templated (an unrooted editor reports an
		// empty size), but its text view is available and lays out exactly what the editor will render:
		// word wrap and the editor's tab stops. Measuring the text view at the block's content width
		// therefore matches the rendered extent.
		TextView textView = editor.TextArea.TextView;
		textView.Measure(new Size(width, maxHeight));

		return Math.Ceiling(textView.DesiredSize.Height) + CodeBlockMeasuredHeightTolerance;
	}

	private sealed class HighlightingCatalog : IMarkdownHighlightingCatalog<IHighlightingDefinition>
	{
		public IHighlightingDefinition? GetDefinition(string name) => HighlightingManager.Instance.GetDefinition(name);

		public IReadOnlyList<IHighlightingDefinition> GetDefinitions() => HighlightingManager.Instance.HighlightingDefinitions;

		public IHighlightingDefinition? GetDefinitionByExtension(string extension) =>
			HighlightingManager.Instance.GetDefinitionByExtension(extension);

		public string GetName(IHighlightingDefinition definition) => definition.Name;
	}
}
