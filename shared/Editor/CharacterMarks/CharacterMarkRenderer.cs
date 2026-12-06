using System.Collections.ObjectModel;
using Nickelony.CodeKit.Editor.CharacterMarks;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
using Pen = Avalonia.Media.IPen;

namespace Nickelony.CodeKit.Editor.Avalonia.CharacterMarks;

#else
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Text;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;

namespace Nickelony.CodeKit.Editor.Wpf.CharacterMarks;

#endif // AVALONIA

/// <summary>
/// Draws each marked character of a text view as a box that names it, and shows its code point and name in a tooltip.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A mark replaces its character with a box holding its <see cref="CharacterMark.Label"/>, so a character
/// with no width shows.
/// </description>
/// </item>
/// <item>
/// <description>
/// The text of the document is unchanged, and the caret, the selection and the clipboard see the character.
/// </description>
/// </item>
/// <item>
/// <description>
/// The colors are the <see cref="EditorResourceKeys"/> keys that start with <c>CharacterMarkRenderer</c>, so a theme
/// switch repaints the view.
/// </description>
/// </item>
/// <item>
/// <description>
/// The renderer adds itself to the element generators and the background renderers of the text view,
/// and reads its kinds from <see cref="Options"/>.
/// </description>
/// </item>
/// <item>
/// <description>Set <see cref="Comments"/> to leave out the comments or the strings of a language.</description>
/// </item>
/// <item>
/// <description>
/// The scan covers the whole document once per version, right after each edit; a document longer
/// than <see cref="MaxTextCharacters"/> shows no marks, and an edit that changes the marks redraws the view.
/// </description>
/// </item>
/// <item><description>Use the renderer on the thread of its text view.</description></item>
/// <item>
/// <description>
/// The renderer adds itself to the background renderers of the text view in its constructor and removes itself in
/// <see cref="Dispose"/>; a host adds nothing.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class CharacterMarkRenderer : VisualLineElementGenerator, IBackgroundRenderer, IDisposable
{
	// The label is drawn smaller than the text, so the box stays compact next to the characters around it.
	private const double LabelSizeRatio = 0.8;

	private const double BoxPadding = 1.0;
	private const double BorderThickness = 1.0;

	private static readonly Brush s_fallbackForeground = new ArgbColor(A: 0xFF, R: 0x6B, G: 0x57, B: 0x00).ToBrush();
	private static readonly Brush s_fallbackBackground = new ArgbColor(A: 0x26, R: 0xBD, G: 0x9B, B: 0x03).ToBrush();
	private static readonly Brush s_fallbackBorderBrush = new ArgbColor(A: 0xFF, R: 0xBD, G: 0x9B, B: 0x03).ToBrush();

	private readonly TextArea _textArea;
	private readonly TextView _textView;
	private readonly DocumentVersionCache<IReadOnlyList<CharacterMark>> _marksCache = new();
	private readonly CharacterMarkTooltipPresenter _tooltip;
	private readonly TextSegment _segment = new();

	private readonly ThemeResourceSource<Brush> _foregroundSource;
	private readonly ThemeResourceSource<Brush> _backgroundSource;

	private readonly ThemePenSource _borderSource;

	private CharacterMarkOptions _options = CharacterMarkOptions.Default;
	private CommentSyntax _comments;

	// The marks of the version that the renderer last read, and the length of that version, so an edit shows what it changed.
	private IReadOnlyList<CharacterMark>? _readMarks;
	private int _readLength;

	private TextDocument? _document;

	private int _maxTextCharacters = 1_000_000;
	private long _revision;
	private bool _isDisposed;

	/// <param name="textArea">The text area whose text view the renderer joins.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textArea"/> is <see langword="null"/>.</exception>
	public CharacterMarkRenderer(TextArea textArea)
	{
		ArgumentNullException.ThrowIfNull(textArea);

		_textArea = textArea;
		_textView = textArea.TextView;

		_foregroundSource = new ThemeResourceSource<Brush>(_textView, EditorResourceKeys.CharacterMarkRendererForeground, s_fallbackForeground);
		_backgroundSource = new ThemeResourceSource<Brush>(_textView, EditorResourceKeys.CharacterMarkRendererBackground, s_fallbackBackground);

		_borderSource = new ThemePenSource(
			owner: _textView,
			brushKey: EditorResourceKeys.CharacterMarkRendererBorderBrush,
			fallbackBrush: s_fallbackBorderBrush,
			thickness: BorderThickness
		);

		_foregroundSource.Changed += (_, _) => Redraw();
		_backgroundSource.Changed += (_, _) => Redraw();
		_borderSource.Changed += (_, _) => Redraw();

		_tooltip = new CharacterMarkTooltipPresenter(_textView, GetMarks);

		_textView.ElementGenerators.Add(this);
		_textView.BackgroundRenderers.Add(this);

		_textView.DocumentChanged += HandleDocumentChanged;
		AttachDocument(textArea.Document);
	}

	/// <summary>
	/// The kinds of character to mark and the scopes to leave out; every kind in code, comments and strings by default.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public CharacterMarkOptions Options
	{
		get => _options;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			_options = value;
			Invalidate();
		}
	}

	/// <summary>
	/// The comment syntax that tells a comment and a string from code; the default leaves nothing out.
	/// </summary>
	public CommentSyntax Comments
	{
		get => _comments;
		set
		{
			_comments = value;
			Invalidate();
		}
	}

	/// <summary>
	/// The length of the longest document that is scanned, in UTF-16 code units; a longer document shows no marks.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned length is negative.</exception>
	/// <remarks>
	/// The default is 1,000,000. Each edit rescans the document on the UI thread, so a larger bound costs time
	/// on every keystroke.
	/// </remarks>
	public int MaxTextCharacters
	{
		get => _maxTextCharacters;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);

			_maxTextCharacters = value;
			Invalidate();
		}
	}

	/// <summary>The layer the boxes draw in, below the text and the selection.</summary>
	public KnownLayer Layer => KnownLayer.Background;

	/// <inheritdoc/>
	public override int GetFirstInterestedOffset(int startOffset)
	{
		IReadOnlyList<CharacterMark> marks = GetMarks();
		int index = CharacterMarkOperations.FindFirstAtOrAfter(marks, startOffset);

		if (index >= marks.Count)
			return -1;

		int offset = marks[index].Offset;

		return offset <= CurrentContext.VisualLine.LastDocumentLine.EndOffset ? offset : -1;
	}

	/// <inheritdoc/>
	public override VisualLineElement? ConstructElement(int offset)
	{
		if (CharacterMarkOperations.FindAt(GetMarks(), offset) is not { } mark)
			return null;

		return new MarkElement(mark.Label, _foregroundSource.Value);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textView"/> or <paramref name="drawingContext"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A view that has not laid out its visual lines, or has no document, draws nothing. A mark inside a collapsed fold
	/// has no element on the visual line, so it draws no box.
	/// </remarks>
	public void Draw(TextView textView, DrawingContext drawingContext)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(drawingContext);

		IReadOnlyList<CharacterMark> marks = GetMarks();

		if (marks.Count == 0 || !textView.VisualLinesValid)
			return;

		ReadOnlyCollection<VisualLine> visualLines = textView.VisualLines;

		if (visualLines.Count == 0)
			return;

		Brush background = _backgroundSource.Value;
		Pen border = _borderSource.Value;

		// A box belongs to a mark element that the line holds. A mark inside a collapsed fold has no element, and its offset would map to the
		// fold's placeholder, so the elements, not the scan, say where a box goes.
		foreach (VisualLine visualLine in visualLines)
		{
			foreach (VisualLineElement element in visualLine.Elements)
			{
				if (element is not MarkElement)
					continue;

				_segment.StartOffset = visualLine.FirstDocumentLine.Offset + element.RelativeTextOffset;
				_segment.EndOffset = _segment.StartOffset + 1;

				foreach (Rect rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, _segment))
				{
					drawingContext.DrawRectangle(
						background,
						border,
						new Rect(x: rect.X - BoxPadding, y: rect.Y, width: rect.Width + (2 * BoxPadding), height: rect.Height)
					);
				}
			}
		}
	}

	/// <summary>Removes the renderer from the text view, closes its tooltip and clears the boxes it drew.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_tooltip.Dispose();

		_textView.ElementGenerators.Remove(this);
		_textView.BackgroundRenderers.Remove(this);

		_textView.DocumentChanged -= HandleDocumentChanged;
		AttachDocument(null);

		_textView.Redraw();
	}

	/// <summary>
	/// Returns the marks of the document in its current version, or none when the document is absent or too long.
	/// </summary>
	private IReadOnlyList<CharacterMark> GetMarks()
	{
		if (_isDisposed || _textArea.Document is not { } document)
			return [];

		// A document over the bound is read as an empty list, so the next edit compares with the list the view was built from.
		IReadOnlyList<CharacterMark> marks = document.TextLength > _maxTextCharacters ? [] : _marksCache.GetOrCreate(document, CreateMarks, _revision);

		_readMarks = marks;
		_readLength = document.TextLength;

		return marks;
	}

	private IReadOnlyList<CharacterMark> CreateMarks(TextDocument document) => CharacterMarkOperations.Scan(document.Text, _options, _comments);

	/// <summary>
	/// Forgets the marks that were found and redraws, which a new option or a new comment syntax makes necessary.
	/// </summary>
	private void Invalidate()
	{
		_revision++;
		_readMarks = null;

		_tooltip.Hide();

		Redraw();
	}

	private void HandleDocumentChanged(object? sender, EventArgs e)
	{
		AttachDocument(_textArea.Document);
		_readMarks = null;
	}

	private void AttachDocument(TextDocument? document)
	{
		if (_document is not null)
			_document.TextChanged -= HandleTextChanged;

		_document = document;

		if (document is not null)
			document.TextChanged += HandleTextChanged;
	}

	private void HandleTextChanged(object? sender, EventArgs e)
	{
		IReadOnlyList<CharacterMark>? before = _readMarks;
		int beforeLength = _readLength;

		IReadOnlyList<CharacterMark> after = GetMarks();

		// The text view redraws the lines that an edit touched, and keeps the other lines with the mark elements they were built with. An edit
		// that opens a comment or a string above a mark leaves it on a line that the view keeps, so a change of the marks redraws the view.
		if (before is not null && !HasSameMarks(before, beforeLength, after, afterLength: _readLength))
			Redraw();
	}

	// The marks agree when what an edit leaves of the earlier list, the marks before it and the marks after it moved by the edit's change of
	// length, is the whole of the later list.
	private static bool HasSameMarks(IReadOnlyList<CharacterMark> before, int beforeLength, IReadOnlyList<CharacterMark> after, int afterLength)
	{
		int shift = afterLength - beforeLength;
		int limit = Math.Min(before.Count, after.Count);

		int head = 0;

		while (head < limit && before[head] == after[head])
			head++;

		int tail = 0;

		while (tail < limit - head)
		{
			CharacterMark earlier = before[before.Count - 1 - tail];

			if (earlier with { Offset = earlier.Offset + shift } != after[after.Count - 1 - tail])
				break;

			tail++;
		}

		return head + tail == before.Count && head + tail == after.Count;
	}

	private void Redraw()
	{
		if (!_isDisposed)
			_textView.Redraw();
	}

	/// <summary>The drawn label of one marked character, which stands in for the character in the line.</summary>
	private sealed class MarkElement(string label, Brush foreground) : FormattedTextElement(label, 1)
	{
		private bool _isStyled;

		/// <inheritdoc/>
		public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context)
		{
			// The element builds its text line from the properties once, and a transformer that runs after the generator cannot recolor the label
			// because the properties are set here and not in a transformer.
			if (!_isStyled)
			{
				_isStyled = true;

				TextRunProperties.SetForegroundBrush(foreground);
				TextRunProperties.SetFontRenderingEmSize(TextRunProperties.FontRenderingEmSize * LabelSizeRatio);
			}

			return base.CreateTextRun(startVisualColumn, context);
		}
	}
}
