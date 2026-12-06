using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Brackets;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Text;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.Editor.Wpf.Brackets;

#endif // AVALONIA

/// <summary>
/// Colors the brackets of a text view by nesting depth, marks the unmatched ones, and highlights the pair at the caret.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Both features start off, so a new colorizer changes nothing until <see cref="IsPairColoringEnabled"/>
/// or <see cref="IsMatchHighlightEnabled"/> is set.
/// </description>
/// </item>
/// <item>
/// <description>
/// Brackets take <see cref="PairBrushes"/> in turn by depth, unmatched brackets take <see cref="UnmatchedBrush"/>,
/// and the pair at the caret takes <see cref="MatchBackground"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The depth colors are the keys <see cref="EditorResourceKeys.BracketPairColorizerDepth1Brush"/>
/// to <see cref="EditorResourceKeys.BracketPairColorizerDepth3Brush"/>, which the text view resolves,
/// so a theme switch repaints it. <see cref="PairBrushes"/> outranks them, and so does a brush that the host assigns
/// to another property.
/// </description>
/// </item>
/// <item>
/// <description>
/// The colorizer adds itself to the line transformers of the text view, so it runs after the transformers
/// added before it and its foreground wins over theirs. A transformer added later runs after the colorizer and wins
/// over it, so a host that adds transformers later, as the language features do, calls <see cref="MoveToEnd"/>
/// after it did.
/// </description>
/// </item>
/// <item>
/// <description>Set <see cref="Comments"/> so that brackets in strings and comments stay plain.</description>
/// </item>
/// <item>
/// <description>
/// The scan covers the whole document once per version, and a document longer than <see cref="MaxTextCharacters"/>
/// shows no bracket colors.
/// </description>
/// </item>
/// <item><description>Use the colorizer on the thread of its text view.</description></item>
/// <item>
/// <description>
/// The colorizer adds itself to the line transformers of the text view in its constructor and removes itself in
/// <see cref="Dispose"/>; a host adds nothing.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class BracketPairColorizer : DocumentColorizingTransformer, IDisposable
{
	private static readonly Brush s_fallbackDepth1Brush = new ArgbColor(A: 0xFF, R: 0x04, G: 0x31, B: 0xFA).ToBrush();
	private static readonly Brush s_fallbackDepth2Brush = new ArgbColor(A: 0xFF, R: 0x31, G: 0x93, B: 0x31).ToBrush();
	private static readonly Brush s_fallbackDepth3Brush = new ArgbColor(A: 0xFF, R: 0x7B, G: 0x38, B: 0x14).ToBrush();
	private static readonly Brush s_fallbackUnmatchedBrush = new ArgbColor(A: 0xFF, R: 0xE5, G: 0x4B, B: 0x4B).ToBrush();
	private static readonly Brush s_fallbackMatchBackground = new ArgbColor(A: 0x60, R: 0x80, G: 0x80, B: 0x80).ToBrush();

	private readonly TextArea _textArea;
	private readonly DocumentVersionCache<IReadOnlyList<BracketToken>> _tokenCache = new();

	private readonly ThemeResourceSource<Brush>[] _depthSources;

	private readonly ThemeResourceSource<Brush> _unmatchedSource;
	private readonly ThemeResourceSource<Brush> _matchBackgroundSource;

	// The brushes of the keys by depth, replaced when one of them changes, and the lists and brushes that the host assigned, which outrank them.
	private Brush[] _themedPairBrushes;
	private Brush[]? _pairBrushes;

	private Brush? _unmatchedBrush;
	private Brush? _matchBackground;

	private IReadOnlyList<BracketPair> _pairs = BracketOperations.StandardPairs;
	private CommentSyntax _comments;
	private TextDocument? _document;
	private IReadOnlyList<BracketToken> _shownTokens = [];
	private int _shownLength;
	private BracketToken? _highlighted;

	private bool _isPairColoringEnabled;
	private bool _isMatchHighlightEnabled;

	private int _maxTextCharacters = 200_000;
	private long _revision;
	private bool _isDisposed;

	/// <param name="textArea">The text area whose text view the colorizer joins.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textArea"/> is <see langword="null"/>.</exception>
	public BracketPairColorizer(TextArea textArea)
	{
		ArgumentNullException.ThrowIfNull(textArea);

		_textArea = textArea;

		TextView textView = textArea.TextView;

		_depthSources =
		[
			new ThemeResourceSource<Brush>(textView, EditorResourceKeys.BracketPairColorizerDepth1Brush, s_fallbackDepth1Brush),
			new ThemeResourceSource<Brush>(textView, EditorResourceKeys.BracketPairColorizerDepth2Brush, s_fallbackDepth2Brush),
			new ThemeResourceSource<Brush>(textView, EditorResourceKeys.BracketPairColorizerDepth3Brush, s_fallbackDepth3Brush),
		];

		_unmatchedSource = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.BracketPairColorizerUnmatchedBrush, s_fallbackUnmatchedBrush);

		_matchBackgroundSource = new ThemeResourceSource<Brush>(
			textView,
			EditorResourceKeys.BracketPairColorizerMatchBrush,
			s_fallbackMatchBackground
		);

		_themedPairBrushes = [.. _depthSources.Select(static source => source.Value)];

		foreach (ThemeResourceSource<Brush> source in _depthSources)
			source.Changed += (_, _) => HandleDepthBrushChanged();

		_unmatchedSource.Changed += (_, _) => Redraw();
		_matchBackgroundSource.Changed += (_, _) => Redraw();

		textView.LineTransformers.Add(this);

		textArea.TextView.DocumentChanged += HandleDocumentChanged;
		textArea.Caret.PositionChanged += HandleCaretPositionChanged;

		AttachDocument(textArea.Document);
	}

	/// <summary>
	/// Whether the brackets take the colors of <see cref="PairBrushes"/> and <see cref="UnmatchedBrush"/>;
	/// <see langword="false"/> by default.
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

	/// <summary>
	/// Whether the bracket at the caret and its partner take <see cref="MatchBackground"/>;
	/// <see langword="false"/> by default.
	/// </summary>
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
	/// <exception cref="ArgumentException">
	/// A pair opens and closes with one character, or two pairs share a character.
	/// </exception>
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

	/// <summary>
	/// The brushes of the nesting depths, used in turn and repeated from the first when the nesting is deeper.
	/// </summary>
	/// <exception cref="ArgumentException">
	/// The assigned list is empty or holds a <see langword="null"/> brush.
	/// </exception>
	/// <remarks>
	/// The getter returns the list the host assigned, or the brushes of the keys of the depths.
	/// Assigning <see langword="null"/> returns to the keys. The list is copied. The brushes should be frozen,
	/// so a shared brush cannot change under the text view.
	/// </remarks>
	[AllowNull]
	public IReadOnlyList<Brush> PairBrushes
	{
		get => _pairBrushes ?? _themedPairBrushes;
		set
		{
			if (value is null)
			{
				_pairBrushes = null;
				Redraw();

				return;
			}

			Brush[] copy = [.. value];

			if (copy.Length == 0 || copy.Any(static brush => brush is null))
				throw new ArgumentException("The list must hold at least one brush, and no null brush.", nameof(value));

			_pairBrushes = copy;
			Redraw();
		}
	}

	/// <summary>The brush of a bracket that has no partner.</summary>
	/// <remarks>
	/// The getter returns the brush
	/// the host assigned, or the brush of <see cref="EditorResourceKeys.BracketPairColorizerUnmatchedBrush"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush UnmatchedBrush
	{
		get => _unmatchedBrush ?? _unmatchedSource.Value;
		set
		{
			_unmatchedBrush = value;
			Redraw();
		}
	}

	/// <summary>The background of the bracket at the caret and its partner.</summary>
	/// <remarks>
	/// The getter returns
	/// the brush the host assigned, or the brush of <see cref="EditorResourceKeys.BracketPairColorizerMatchBrush"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush MatchBackground
	{
		get => _matchBackground ?? _matchBackgroundSource.Value;
		set
		{
			_matchBackground = value;
			Redraw();
		}
	}

	/// <summary>
	/// The length of the longest document that is scanned, in UTF-16 code units; a longer document shows
	/// no bracket colors.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned length is negative.</exception>
	/// <remarks>
	/// The default is 200,000. Each edit rescans the whole document on the UI thread, and the scan costs time
	/// and memory in proportion to the length, so a host that raises the bound accepts that cost on every keystroke.
	/// </remarks>
	public int MaxTextCharacters
	{
		get => _maxTextCharacters;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);

			_maxTextCharacters = value;
			Redraw();
		}
	}

	/// <summary>
	/// Moves the colorizer behind the other line transformers of its text view, so its foreground wins over theirs again.
	/// </summary>
	/// <remarks>
	/// The colorizer joins the transformers in its constructor, so a transformer that the host or a feature adds
	/// afterward runs behind it. A call after such an addition puts the colorizer last, and a colorizer that is last
	/// already stays where it is. After <see cref="Dispose"/> the call does nothing, because the colorizer has left the list.
	/// </remarks>
	public void MoveToEnd()
	{
		if (LineTransformerOrder.MoveToEnd(_textArea.TextView, this))
			_textArea.TextView.Redraw();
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

		// The brackets that this line is colored from are the ones that the next edit is compared with.
		_shownTokens = tokens;
		_shownLength = CurrentContext.Document.TextLength;

		for (int index = BracketOperations.FindFirstAtOrAfter(tokens, line.Offset); index < tokens.Count && tokens[index].Offset < end; index++)
		{
			BracketToken token = tokens[index];

			Brush? foreground = _isPairColoringEnabled ? ChooseForeground(token) : null;
			Brush? background = IsHighlighted(token) ? MatchBackground : null;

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

	private Brush ChooseForeground(BracketToken token)
	{
		if (!token.IsMatched)
			return UnmatchedBrush;

		Brush[] pairBrushes = _pairBrushes ?? _themedPairBrushes;

		return pairBrushes[token.Depth % pairBrushes.Length];
	}

	private void HandleDepthBrushChanged()
	{
		_themedPairBrushes = [.. _depthSources.Select(static source => source.Value)];
		Redraw();
	}

	private bool IsHighlighted(BracketToken token) =>
		_highlighted is { } highlighted && (token.Offset == highlighted.Offset || token.Offset == highlighted.PartnerOffset);

	/// <summary>
	/// Returns the brackets of the document in its current version, or none when the document is absent or too long.
	/// </summary>
	private IReadOnlyList<BracketToken> GetTokens()
	{
		if (_textArea.Document is not { } document || document.TextLength > _maxTextCharacters)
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
	/// Forgets the brackets that were shown and the pair that was highlighted, which a new comment syntax or kind
	/// of bracket can change.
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

		int length = _textArea.Document?.TextLength ?? 0;

		// An edit that leaves the depth, the partnership and the place of every bracket as they were changes the colors of the edited line only,
		// which the text view redraws by itself.
		if (_isPairColoringEnabled && !HasSameShape(first: _shownTokens, firstLength: _shownLength, second: tokens, secondLength: length))
			Redraw();

		_shownTokens = tokens;
		_shownLength = length;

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

	// The shape is the same when each bracket keeps its depth and partner, and the offsets moved only by the edit: the
	// brackets before it stayed, and the ones after it shifted by the change in length. An edit that makes one bracket code
	// and another not leaves the depths as they were and the offsets out of step.
	private static bool HasSameShape(IReadOnlyList<BracketToken> first, int firstLength, IReadOnlyList<BracketToken> second, int secondLength)
	{
		if (first.Count != second.Count)
			return false;

		int shift = secondLength - firstLength;
		bool isAfterEdit = false;

		for (int index = 0; index < first.Count; index++)
		{
			if (first[index].Depth != second[index].Depth || first[index].IsMatched != second[index].IsMatched)
				return false;

			int moved = second[index].Offset - first[index].Offset;

			if (moved == shift)
				isAfterEdit = true;
			else if (isAfterEdit || moved != 0)
				return false;
		}

		return true;
	}
}
