using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Editor.Wpf.Rendering;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;

#endif // AVALONIA

/// <summary>Applies the styles that a resolver gives semantic tokens while the editor renders the text view.</summary>
/// <remarks>
/// <para>
/// A host that added the colorizer itself removes it from the text view's line transformers before the view
/// is torn down; the controller of <see cref="SemanticTokensControllerFactory"/> removes its own on <c>Dispose</c>.
/// <see cref="SetTokens"/> and <see cref="ClearTokens"/> must be called on the UI thread and throw
/// <see cref="InvalidOperationException"/> off it.
/// </para>
/// <para>
/// The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesDecorationsGuide.md#semantic-tokens">guide</see>
/// owns how a token set follows the edits, how it is drawn and ordered, and what a push redraws.
/// </para>
/// </remarks>
public sealed class SemanticTokensColorizer : DocumentColorizingTransformer
{
	private readonly TextView _textView;
	private readonly ISemanticTokenStyleResolver _styleResolver;

	// The positions of one line's tokens in paint order, reused by every line the render pass colorizes.
	private readonly List<int> _lineTokens = [];

	// The typefaces that bold and italic styles derive from the base typefaces of the elements they paint.
	private readonly DerivedTypefaceCache _typefaceCache = new();

	// The tokens on show, at the positions they have in the text as it is when the set last caught up with its document; null while there are none.
	private SemanticTokenSet? _shown;

	// The document the shown set belongs to and the version of its text that the set's positions address.
	private TextDocument? _shownDocument;
	private ITextSourceVersion? _shownVersion;

	/// <param name="textView">The text view that will be redrawn when semantic styles change.</param>
	/// <param name="styleResolver">The resolver that maps tokens to visual styles.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textView"/> or <paramref name="styleResolver"/> is <see langword="null"/>.
	/// </exception>
	public SemanticTokensColorizer(TextView textView, ISemanticTokenStyleResolver styleResolver)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(styleResolver);

		_textView = textView;
		_styleResolver = styleResolver;
	}

	/// <summary>Replaces the semantic tokens shown in the text view.</summary>
	/// <param name="tokens">
	/// The semantic tokens to show, whose ranges address the text as it is now; an empty collection clears
	/// the shown tokens.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the shown tokens changed (or were cleared);
	/// <see langword="false"/> when the push changed nothing, because the tokens shown now are the pushed ones,
	/// because an empty collection cleared nothing, or because the view has no document.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="tokens"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	/// <remarks>
	/// The token collection is copied, so mutating the caller's list afterwards does not affect the colorizer.
	/// The text view redraws only the lines that hold a token which the push adds, removes or restyles, so an equal
	/// push redraws nothing.
	/// </remarks>
	public bool SetTokens(IReadOnlyList<SemanticToken> tokens)
	{
		ArgumentNullException.ThrowIfNull(tokens);

		_textView.Dispatcher.VerifyAccess();

		if (tokens.Count == 0)
			return ClearTokens();

		TextDocument? document = _textView.Document;

		if (document is null)
		{
			Detach();
			return false;
		}

		CatchUp(document);

		var next = new SemanticTokenSet(tokens, document.TextLength);
		IReadOnlyList<TextRange> changed = next.FindChangedRanges(_shown);

		if (changed.Count == 0)
			return false;

		_shown = next;
		_shownDocument = document;
		_shownVersion = document.Version;

		RedrawRanges(changed);

		return true;
	}

	/// <summary>Removes all semantic token styling from the text view.</summary>
	/// <returns>
	/// <see langword="true"/> when shown tokens were removed and their lines were redrawn;
	/// <see langword="false"/> when no tokens are shown.
	/// </returns>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	public bool ClearTokens()
	{
		_textView.Dispatcher.VerifyAccess();

		if (_shown is null)
			return false;

		if (_textView.Document is { } document)
			CatchUp(document);

		SemanticTokenSet? previous = _shown;

		Detach();

		if (previous is not null)
			RedrawRanges(SemanticTokenSet.Empty.FindChangedRanges(previous));

		return true;
	}

	/// <inheritdoc/>
	protected override void ColorizeLine(DocumentLine line)
	{
		// The common unstyled case must not pay a position lookup per rendered line.
		if (_shown is null)
			return;

		CatchUp(CurrentContext.Document);

		if (_shown is not { Count: > 0 } shown)
			return;

		int lineStartOffset = line.Offset;
		int lineEndOffset = line.EndOffset;

		shown.CollectOverlapping(new TextRange(lineStartOffset, line.Length), _lineTokens);

		// A token that spans several lines is drawn on each of them, clipped to the line, so the styles of a token come from the
		// current theme every time the line is drawn.
		foreach (int index in _lineTokens)
		{
			TextRange span = shown.GetRange(index);

			if (CreateStyle(shown.GetToken(index)) is { } style)
				ChangeLinePart(Math.Max(span.Offset, lineStartOffset), Math.Min(span.EndOffset, lineEndOffset), style);
		}

		_lineTokens.Clear();
	}

	// Moves the shown tokens through the changes made to their document since the last call. A document other than the shown one, or a version
	// that the document keeps no changes for, leaves the shown tokens naming text that is not there, so they go.
	private void CatchUp(TextDocument document)
	{
		if (_shown is null)
			return;

		ITextSourceVersion current = document.Version;

		if (ReferenceEquals(_shownVersion, current))
			return;

		if (!ReferenceEquals(_shownDocument, document) || _shownVersion is null || !_shownVersion.BelongsToSameDocumentAs(current))
		{
			Detach();
			return;
		}

		foreach (TextChangeEventArgs change in _shownVersion.GetChangesTo(current))
		{
			foreach (TextChange textChange in DocumentChangeConversion.ToTextChanges(change))
				_shown.Apply(textChange);
		}

		_shownVersion = current;
	}

	private void Detach()
	{
		_shown = null;
		_shownDocument = null;
		_shownVersion = null;
	}

	// The text view counts a range as touching the lines that end where it starts and the lines that start where it ends, so the range is narrowed by
	// one character at each end to redraw the lines that hold the span and no more.
	private void RedrawRanges(IReadOnlyList<TextRange> ranges)
	{
		foreach (TextRange range in ranges)
			_textView.Redraw(range.Offset + 1, Math.Max(0, range.Length - 2));
	}

	private Action<VisualLineElement>? CreateStyle(SemanticToken token)
	{
		TextRunStyle style = _styleResolver.Resolve(token);

		if (!style.HasFormatting)
			return null;

		// A bold or italic style takes its typeface from the cache, which derives it once per base typeface instead of once per element and pass.
		if (style.IsBold || style.IsItalic)
			return element => TextRunStyleApplier.Apply(element, style, _typefaceCache.GetOrAdd(style, element.TextRunProperties.Typeface));

		return element => TextRunStyleApplier.Apply(element, style);
	}
}
