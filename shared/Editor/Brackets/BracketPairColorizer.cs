using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.Editor.Scanning;
#if AVALONIAEDIT
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Brush = Avalonia.Media.IBrush;
#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Text;
using Brush = System.Windows.Media.Brush;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Brackets;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Brackets;

#endif

/// <summary>Colors the brackets of a text view by nesting depth, marks the unmatched ones, and highlights the pair at the caret.</summary>
/// <remarks>
/// <para>
/// Both features start off, so a new colorizer changes nothing until <see cref="IsPairColoringEnabled"/>
/// or <see cref="IsMatchHighlightEnabled"/> is set. The brushes start with sample colors; an <c>EditorVisualPalette</c> assigns those of a theme
/// in one call. A bracket colors with <see cref="PairBrushes"/> in turn by depth, an unmatched bracket with <see cref="UnmatchedBrush"/>,
/// and the pair at the caret gets <see cref="MatchBackground"/>.
/// </para>
/// <para>
/// The colorizer adds itself to the line transformers of the text view, so it runs after the transformers added earlier
/// and its foreground wins over theirs. Set <see cref="Comments"/> so that brackets in strings and comments stay plain. The scan covers the whole
/// document once per version, and a document longer than <see cref="MaxTextLength"/> shows no bracket colors. Use the colorizer on the thread
/// of its text view.
/// </para>
/// </remarks>
public sealed class BracketPairColorizer : DocumentColorizingTransformer, IDisposable
{
	private static readonly Brush[] s_sampleBrushes =
	[
		BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0xFF, r: 0xFF, g: 0xD7, b: 0x00)),
		BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0xFF, r: 0xDA, g: 0x70, b: 0xD6)),
		BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0xFF, r: 0x17, g: 0x9F, b: 0xFF)),
	];

	private static readonly Brush s_sampleUnmatchedBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0xFF, r: 0xE5, g: 0x4B, b: 0x4B));
	private static readonly Brush s_sampleMatchBackground = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x60, r: 0x80, g: 0x80, b: 0x80));

	private readonly TextArea _textArea;
	private readonly DocumentVersionCache<IReadOnlyList<BracketToken>> _tokenCache = new();

	private Brush[] _pairBrushes = s_sampleBrushes;

	private Brush _unmatchedBrush = s_sampleUnmatchedBrush;
	private Brush _matchBackground = s_sampleMatchBackground;

	private IReadOnlyList<BracketPair> _pairs = BracketOperations.StandardPairs;
	private CommentSyntax _comments;
	private TextDocument? _document;
	private IReadOnlyList<BracketToken> _shownTokens = [];
	private BracketToken? _highlighted;

	private bool _isPairColoringEnabled;
	private bool _isMatchHighlightEnabled;

	private int _maxTextLength = 200_000;
	private long _revision;
	private bool _isDisposed;

	/// <param name="textArea">The text area whose text view the colorizer joins.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textArea"/> is <see langword="null"/>.</exception>
	public BracketPairColorizer(TextArea textArea)
	{
		ArgumentNullException.ThrowIfNull(textArea);

		_textArea = textArea;

		textArea.TextView.LineTransformers.Add(this);

		textArea.TextView.DocumentChanged += HandleDocumentChanged;
		textArea.Caret.PositionChanged += HandleCaretPositionChanged;

		AttachDocument(textArea.Document);
	}

	/// <summary>
	/// Whether the brackets take the colors of <see cref="PairBrushes"/> and <see cref="UnmatchedBrush"/>; <see langword="false"/> by default.
	/// </summary>
	public bool IsPairColoringEnabled
	{
		get => _isPairColoringEnabled;
		set
		{
			_isPairColoringEnabled = value;
			Redraw();
		}
	}

	/// <summary>Whether the bracket at the caret and its partner take <see cref="MatchBackground"/>; <see langword="false"/> by default.</summary>
	public bool IsMatchHighlightEnabled
	{
		get => _isMatchHighlightEnabled;
		set
		{
			_isMatchHighlightEnabled = value;
			UpdateHighlight();
			Redraw();
		}
	}

	/// <summary>The comment syntax whose strings and comments hold no brackets; the default skips nothing.</summary>
	public CommentSyntax Comments
	{
		get => _comments;
		set
		{
			_comments = value;
			_revision++;

			ResetShownTokens();
			Redraw();
		}
	}

	/// <summary>The kinds of bracket the colorizer finds; the round, square and curly brackets by default.</summary>
	/// <exception cref="ArgumentNullException">The assigned list is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A pair opens and closes with one character, or two pairs share a character.</exception>
	/// <remarks>
	/// The list is copied.
	/// </remarks>
	public IReadOnlyList<BracketPair> Pairs
	{
		get => _pairs;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			// The scan of an empty text checks the pairs without a document.
			BracketOperations.Scan([], default, value);

			_pairs = [.. value];
			_revision++;

			ResetShownTokens();
			Redraw();
		}
	}

	/// <summary>The brushes of the nesting depths, used in turn and repeated from the first when the nesting is deeper.</summary>
	/// <exception cref="ArgumentNullException">The assigned list is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned list is empty or holds a <see langword="null"/> brush.</exception>
	/// <remarks>
	/// The list is copied. The brushes should be frozen, so a shared brush cannot change under the text view.
	/// </remarks>
	public IReadOnlyList<Brush> PairBrushes
	{
		get => _pairBrushes;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			Brush[] copy = [.. value];

			if (copy.Length == 0 || copy.Any(static brush => brush is null))
				throw new ArgumentException("The list must hold at least one brush, and no null brush.", nameof(value));

			_pairBrushes = copy;
			Redraw();
		}
	}

	/// <summary>The brush of a bracket that has no partner.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	public Brush UnmatchedBrush
	{
		get => _unmatchedBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			_unmatchedBrush = value;
			Redraw();
		}
	}

	/// <summary>The background of the bracket at the caret and its partner.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	public Brush MatchBackground
	{
		get => _matchBackground;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			_matchBackground = value;
			Redraw();
		}
	}

	/// <summary>The length of the longest document that is scanned, in UTF-16 code units; a longer document shows no bracket colors.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned length is negative.</exception>
	/// <remarks>
	/// The default is 200,000. Each edit rescans the whole document on the UI thread, and the scan costs time and memory in proportion to the length,
	/// so a host that raises the bound accepts that cost on every keystroke.
	/// </remarks>
	public int MaxTextLength
	{
		get => _maxTextLength;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);

			_maxTextLength = value;
			Redraw();
		}
	}

	/// <summary>Removes the colorizer from the text view and clears the colors it painted.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_textArea.TextView.LineTransformers.Remove(this);

		_textArea.TextView.DocumentChanged -= HandleDocumentChanged;
		_textArea.Caret.PositionChanged -= HandleCaretPositionChanged;

		AttachDocument(null);
		_textArea.TextView.Redraw();
	}

	/// <inheritdoc/>
	protected override void ColorizeLine(DocumentLine line)
	{
		if (!_isPairColoringEnabled && _highlighted is null)
			return;

		IReadOnlyList<BracketToken> tokens = GetTokens();
		int end = line.EndOffset;

		for (int index = BracketOperations.FindFirstAtOrAfter(tokens, line.Offset); index < tokens.Count && tokens[index].Offset < end; index++)
		{
			BracketToken token = tokens[index];

			Brush? foreground = _isPairColoringEnabled ? ChooseForeground(token) : null;
			Brush? background = IsHighlighted(token) ? _matchBackground : null;

			if (foreground is null && background is null)
				continue;

			ChangeLinePart(
				token.Offset,
				token.Offset + 1,

				element =>
				{
					// The range reaches an element without text that stands at the bracket, such as an inlay hint, and its colors are not the bracket's.
					if (element.DocumentLength == 0)
						return;

					if (foreground is not null)
						element.TextRunProperties.SetForegroundBrush(foreground);

					if (background is not null)
						element.TextRunProperties.SetBackgroundBrush(background);
				}
			);
		}
	}

	private Brush ChooseForeground(BracketToken token) => token.IsMatched ? _pairBrushes[token.Depth % _pairBrushes.Length] : _unmatchedBrush;

	private bool IsHighlighted(BracketToken token) =>
		_highlighted is { } highlighted && (token.Offset == highlighted.Offset || token.Offset == highlighted.PartnerOffset);

	/// <summary>Returns the brackets of the document in its current version, or none when the document is absent or too long.</summary>
	private IReadOnlyList<BracketToken> GetTokens()
	{
		if (_textArea.Document is not { } document || document.TextLength > _maxTextLength)
			return [];

		return _tokenCache.GetOrCreate(document, CreateTokens, _revision);
	}

	private IReadOnlyList<BracketToken> CreateTokens(TextDocument document) => BracketOperations.Scan(document.Text, _comments, _pairs);

	private void Redraw()
	{
		if (!_isDisposed)
			_textArea.TextView.Redraw();
	}

	/// <summary>
	/// Forgets the brackets that were shown and the pair that was highlighted, which a new comment syntax or kind of bracket can change.
	/// </summary>
	private void ResetShownTokens()
	{
		_shownTokens = [];
		UpdateHighlight();
	}

	private void HandleDocumentChanged(object? sender, EventArgs e)
	{
		AttachDocument(_textArea.Document);

		_shownTokens = [];
		_highlighted = null;

		UpdateHighlight();
		Redraw();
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
		if (!_isPairColoringEnabled && !_isMatchHighlightEnabled)
			return;

		IReadOnlyList<BracketToken> tokens = GetTokens();

		// An edit that leaves the depth and the partnership of every bracket as they were changes the colors of the edited line only, which the
		// text view redraws by itself.
		if (_isPairColoringEnabled && !HasSameShape(_shownTokens, tokens))
			Redraw();

		_shownTokens = tokens;
		UpdateHighlight();
	}

	private void HandleCaretPositionChanged(object? sender, EventArgs e) => UpdateHighlight();

	private void UpdateHighlight()
	{
		BracketToken? next = null;

		if (_isMatchHighlightEnabled && _textArea.Document is not null)
		{
			IReadOnlyList<BracketToken> tokens = GetTokens();

			if (BracketOperations.FindAtCaret(tokens, _textArea.Caret.Offset) is { IsMatched: true } found)
				next = found;
		}

		BracketToken? previous = _highlighted;

		if (previous is null && next is null)
			return;

		if (previous is { } old && next is { } current && IsSamePair(old, current))
			return;

		_highlighted = next;

		RedrawBracket(previous);
		RedrawBracket(next);
	}

	private void RedrawBracket(BracketToken? token)
	{
		if (token is not { } bracket)
			return;

		int length = _textArea.Document?.TextLength ?? 0;

		foreach (int offset in new[] { bracket.Offset, bracket.PartnerOffset })
		{
			if (offset >= 0 && offset < length)
				_textArea.TextView.Redraw(offset, 1);
		}
	}

	private static bool IsSamePair(BracketToken first, BracketToken second)
	{
		return (first.Offset == second.Offset && first.PartnerOffset == second.PartnerOffset)
		|| (first.Offset == second.PartnerOffset && first.PartnerOffset == second.Offset);
	}

	private static bool HasSameShape(IReadOnlyList<BracketToken> first, IReadOnlyList<BracketToken> second)
	{
		if (first.Count != second.Count)
			return false;

		for (int index = 0; index < first.Count; index++)
		{
			if (first[index].Depth != second[index].Depth || first[index].IsMatched != second[index].IsMatched)
				return false;
		}

		return true;
	}
}
