using Nickelony.CodeKit.LanguageFeatures.Controllers.InlineCompletions;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.InlineCompletions;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using LogicalDirection = System.Windows.Documents.LogicalDirection;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.InlineCompletions;

#endif // AVALONIA

/// <summary>
/// Draws the suggestion of an inline completion as faded text after the caret, without changing the text
/// the document holds.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The ghost text takes horizontal space at the caret offset and owns no offset of its own, so the caret,
/// the selection and the text of the document never see it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The caret stays in front of the ghost text, and a key press that moves the caret forward from there crosses it.
/// </description>
/// </item>
/// <item>
/// <description>
/// Only the first line of the suggestion is drawn. A suggestion of several lines ends in a marker that says
/// more text follows.
/// </description>
/// </item>
/// <item>
/// <description>The host removes the generator from the text view before the view is torn down.</description>
/// </item>
/// <item>
/// <description>
/// The generator is single-threaded: call its members from the thread that owns the view.
/// The controller of <see cref="InlineCompletionControllerFactory"/> sets the ghost.
/// </description>
/// </item>
/// <item>
/// <description>
/// The ghost
/// text takes the color of the key <see cref="LanguageFeaturesResourceKeys.InlineCompletionGeneratorForeground"/>,
/// which the text view resolves, so a switch of the theme variant redraws it. A <see cref="Style"/> that the host
/// assigns outranks the key.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class InlineCompletionGenerator : VisualLineElementGenerator, IVisualLineTransformer
{
	private const string ContinuationMarker = "…";

	private static readonly Brush s_fallbackForeground = new ArgbColor(A: 0xFF, R: 0x80, G: 0x80, B: 0x80).ToBrush();

	private readonly TextView _textView;
	private readonly ThemedTextRunStyle _themedStyle;

	// The style that the host assigned, which outranks the style of the key.
	private TextRunStyle? _style;
	private TextDocument? _document;

	/// <param name="textView">The text view that is redrawn when the ghost text changes.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textView"/> is <see langword="null"/>.</exception>
	public InlineCompletionGenerator(TextView textView)
	{
		ArgumentNullException.ThrowIfNull(textView);

		_textView = textView;

		_themedStyle = new ThemedTextRunStyle(
			owner: textView,
			foregroundKey: LanguageFeaturesResourceKeys.InlineCompletionGeneratorForeground,
			fallbackForeground: s_fallbackForeground,
			isItalic: false
		);

		_themedStyle.Changed += (_, _) => _textView.Redraw();
	}

	/// <summary>
	/// How the ghost text is drawn, or <see langword="null"/> for the text of the key of the generator.
	/// </summary>
	/// <remarks>
	/// A style assigned between passes applies to the next pass, so the view is redrawn when the style changes.
	/// </remarks>
	public TextRunStyle? Style
	{
		get => _style;
		set
		{
			_style = value;
			_textView.Redraw();
		}
	}

	/// <summary>The style the ghost text is drawn with now.</summary>
	internal TextRunStyle EffectiveStyle => _style ?? _themedStyle.Value;

	/// <summary>The suggestion on show, or <see langword="null"/> when none is.</summary>
	public InlineCompletionGhost? Ghost { get; private set; }

	/// <summary>
	/// Shows a suggestion after the caret, or removes the one on show when the argument is <see langword="null"/>,
	/// and redraws the view.
	/// </summary>
	/// <param name="ghost">The suggestion, whose offset is the caret offset in the text the view shows.</param>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	/// <remarks>
	/// A suggestion at an offset beyond the text of the view, or in a view without a document, draws nothing.
	/// </remarks>
	public void SetGhost(InlineCompletionGhost? ghost)
	{
		_textView.Dispatcher.VerifyAccess();

		Ghost = ghost;
		_document = _textView.Document;

		_textView.Redraw();
	}

	/// <inheritdoc/>
	public override int GetFirstInterestedOffset(int startOffset)
	{
		if (
			Ghost is not { } ghost
			|| !ReferenceEquals(CurrentContext.Document, _document)
			|| ghost.Offset < startOffset
			|| ghost.Offset > CurrentContext.Document.TextLength
		)
		{
			return -1;
		}

		return ghost.Offset <= CurrentContext.VisualLine.LastDocumentLine.EndOffset ? ghost.Offset : -1;
	}

	/// <inheritdoc/>
	public override VisualLineElement? ConstructElement(int offset)
	{
		if (Ghost is not { } ghost || ghost.Offset != offset)
			return null;

		string text = ToDrawnText(ghost.Text);

		return text.Length == 0 ? null : new GhostElement(text, CurrentContext.VisualLine);
	}

	/// <inheritdoc/>
	public void Transform(ITextRunConstructionContext context, IList<VisualLineElement> elements)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(elements);

		// The common case of a view without a suggestion must not pay a pass over the elements of each rendered line.
		if (Ghost is null)
			return;

		foreach (VisualLineElement element in elements)
		{
			if (element is GhostElement)
				TextRunStyleApplier.Apply(element, EffectiveStyle);
		}
	}

	// The first line of the suggestion, ending in a marker when more lines follow.
	private static string ToDrawnText(string text)
	{
		int lineEnd = text.AsSpan().IndexOfAny('\r', '\n');
		return lineEnd < 0 ? text : text[..lineEnd] + ContinuationMarker;
	}

	/// <summary>The drawn text of the suggestion, which holds no caret stop of its own.</summary>
	private sealed class GhostElement(string text, VisualLine visualLine) : FormattedTextElement(text, 0)
	{
		/// <inheritdoc/>
		public override int GetNextCaretPosition(int visualColumn, LogicalDirection direction, CaretPositioningMode mode)
		{
			// A caret in front of the text leaves for the stop beyond it, as if the text were not there, so it costs no key press.
			if (direction == LogicalDirection.Forward && visualColumn == VisualColumn)
				return visualLine.GetNextCaretPosition(visualColumn: VisualColumn + VisualLength, direction, mode, allowVirtualSpace: false);

			if (direction == LogicalDirection.Backward && visualColumn > VisualColumn)
				return visualLine.GetNextCaretPosition(VisualColumn, direction, mode, allowVirtualSpace: false);

			return -1;
		}
	}
}
