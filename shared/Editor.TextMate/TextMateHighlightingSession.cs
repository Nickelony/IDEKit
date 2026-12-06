using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.Overview;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.TextMate;
using Nickelony.Toolkit.ColorSpaces;
using TextMateSharp.Grammars;
using TextMateSharp.Model;
using ModelRange = TextMateSharp.Model.Range;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using SolidBrush = Avalonia.Media.ISolidColorBrush;

namespace Nickelony.CodeKit.TextMate.Avalonia;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using SolidBrush = System.Windows.Media.SolidColorBrush;

namespace Nickelony.CodeKit.TextMate.Wpf;

#endif // AVALONIA

/// <summary>
/// Owns the TextMate highlighting of one text view and the document it renders, from the first token to the removal
/// of its colors.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="Start(TextView, IGrammar, TextMateTokenTheme, ILogger)"/> creates
/// an incremental line list over the document, the TextMateSharp <see cref="TMModel"/> bound to it, a style resolver
/// for the theme, and a colorizer. It starts tokenization with the supplied grammar and inserts the colorizer first
/// among the view's <see cref="TextView.LineTransformers"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The syntax colors are the bottom layer, so a transformer that colors over them, such as semantic tokens,
/// keeps its colors no matter when it was added.
/// </description>
/// </item>
/// <item>
/// <description>
/// The session is bound to the document it was started with, so following a document swap stays host policy:
/// dispose the session and start a new one for the new document instead of rebinding.
/// </description>
/// </item>
/// <item>
/// <description>
/// The session owns every part it composes and disposes them in the safe order, because a part disposed early
/// desynchronizes the session.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="Dispose"/> detaches the colorizer from the model first and disposes the model afterwards,
/// which also disposes the line list.
/// </description>
/// </item>
/// <item>
/// <description>
/// Dispose removes the colorizer from the view's line transformers on the view's thread, posted there when called
/// from another thread. <see cref="Dispose"/> is idempotent.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class TextMateHighlightingSession : IDisposable, ILineColorSource, IModelTokensChangedListener
{
	// A token ends where the next one starts, and the last one runs to the end of its line, which the run length stands for.
	private const int LastRunLength = 100_000;

	private readonly ConditionalWeakTable<List<TMToken>, LineColorRun[]> _lineColors = [];

	private readonly TextView _textView;
	private readonly ILogger? _logger;

	private TextMateTokenTheme _theme;
	private int _isDisposed;

	private TextMateHighlightingSession(
		TextView textView,
		TextMateDocumentLineList lineList,
		TMModel model,
		TextMateTokenTheme theme,
		TextMateThemeStyleResolver styleResolver,
		TextMateColorizer colorizer,
		ILogger? logger
	)
	{
		_textView = textView;
		_theme = theme;
		_logger = logger;

		LineList = lineList;
		Model = model;
		StyleResolver = styleResolver;
		Colorizer = colorizer;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Raised from the tokenizer thread of the model when it tokenizes lines, and from the thread
	/// of the view when a new theme recolors every line, so a subscriber that touches thread-affine state marshals
	/// to its own thread.
	/// </remarks>
	public event EventHandler<LineColorsChangedEventArgs>? LineColorsChanged;

	/// <summary>The incremental line list that feeds the model and tracks the session's document.</summary>
	internal TextMateDocumentLineList LineList { get; }

	/// <summary>The model that tokenizes the session's document.</summary>
	internal TMModel Model { get; }

	/// <summary>The resolver that translates token scopes into the styles of <see cref="Theme"/>.</summary>
	internal TextMateThemeStyleResolver StyleResolver { get; private set; }

	/// <summary>
	/// The token theme that colors the view; a new one recolors it without tokenizing the document again.
	/// </summary>
	/// <exception cref="ArgumentNullException">The new theme is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the view.</exception>
	public TextMateTokenTheme Theme
	{
		get => _theme;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			UiDispatcher.From(_textView.Dispatcher).VerifyAccess();

			var styleResolver = new TextMateThemeStyleResolver(value, _logger);

			_theme = value;
			StyleResolver = styleResolver;

			Colorizer.ApplyStyleResolver(styleResolver);
			_lineColors.Clear();
			_textView.Redraw();

			// The tokens stay, so only the colors of every line changed.
			LineColorsChanged?.Invoke(this, new LineColorsChangedEventArgs(0, int.MaxValue - 1));
		}
	}

	/// <summary>The colorizer that applies the resolved styles while the view renders.</summary>
	internal TextMateColorizer Colorizer { get; }

	/// <summary>
	/// Creates the highlighting resources for a text view and the document it renders and starts tokenization
	/// with the supplied grammar.
	/// </summary>
	/// <param name="textView">
	/// The text view whose document is tokenized and which is redrawn when tokens change.
	/// </param>
	/// <param name="grammar">The grammar that tokenizes the document.</param>
	/// <param name="theme">The token theme that resolves token scopes into visual styles.</param>
	/// <param name="logger">An optional logger that reports theme rules the resolver cannot apply.</param>
	/// <returns>The started session; the caller owns its disposal.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textView"/>, <paramref name="grammar"/>, or <paramref name="theme"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns the view, or the view has no document; assign one before starting
	/// a session.
	/// </exception>
	/// <remarks>
	/// The method takes ownership of the resources it creates. When creating a resource
	/// or applying the grammar fails, the colorizer is detached and the model, which also disposes the line list,
	/// is disposed before the failure is rethrown, so a failed start leaves no tokenizer thread, model listener,
	/// or document subscription behind.
	/// </remarks>
	public static TextMateHighlightingSession Start(TextView textView, IGrammar grammar, TextMateTokenTheme theme, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(grammar);
		ArgumentNullException.ThrowIfNull(theme);

		return Start(textView, grammar, theme, logger, testHooks: null);
	}

	/// <summary>
	/// Creates the session and invokes the supplied test hook once the resources exist and before the grammar
	/// is applied.
	/// </summary>
	internal static TextMateHighlightingSession Start(
		TextView textView,
		IGrammar grammar,
		TextMateTokenTheme theme,
		ILogger? logger,
		TextMateHighlightingSessionTestHooks? testHooks
	)
	{
		UiDispatcher.From(textView.Dispatcher).VerifyAccess();

		TextDocument document = textView.Document ?? throw new InvalidOperationException("The text view has no document to tokenize.");

		var lineList = new TextMateDocumentLineList(document);

		TMModel? model = null;
		TextMateColorizer? colorizer = null;

		try
		{
			model = new TMModel(lineList);
			var styleResolver = new TextMateThemeStyleResolver(theme, logger);

			colorizer = new TextMateColorizer(textView, model, styleResolver);

			testHooks?.LineListCreated?.Invoke(lineList);

			// The colorizer registers its token-change listener while it is constructed, so the grammar
			// must start the tokenizer only afterwards; otherwise, the first notification could be raised
			// without a listener and the affected line would stay uncolored until the next change.
			model.SetGrammar(grammar);
			textView.LineTransformers.Insert(0, colorizer);

			var session = new TextMateHighlightingSession(textView, lineList, model, theme, styleResolver, colorizer, logger);

			model.AddModelTokensChangedListener(session);

			return session;
		}
		catch
		{
			// The resources are rolled back in the same order the session's own disposal uses: the
			// colorizer first, then the model, whose disposal also detaches the line list from the
			// document. A line list whose model was never created is disposed directly, and the original
			// failure is rethrown unchanged.
			colorizer?.Dispose();

			if (model is not null)
				model.Dispose();
			else
				lineList.Dispose();

			throw;
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The runs come from the tokens of the model, which tokenizes every line in the background
	/// and not only the lines on screen, and from the foreground colors of <see cref="Theme"/>. A token without a solid
	/// foreground color has no run.
	/// </remarks>
	public IReadOnlyList<LineColorRun>? GetLineColors(int lineIndex)
	{
		if (Volatile.Read(ref _isDisposed) != 0 || lineIndex < 0 || lineIndex >= LineList.GetNumberOfLines())
			return null;

		List<TMToken>? tokens = Model.GetLineTokens(lineIndex);

		// A line the tokenizer has not reached yet has no colors, and its notification redraws the minimap once it has.
		if (tokens is null || Model.IsLineInvalid(lineIndex))
			return null;

		if (_lineColors.TryGetValue(tokens, out LineColorRun[]? cached))
			return cached;

		List<LineColorRun> runs = new(tokens.Count);

		for (int i = 0; i < tokens.Count; i++)
		{
			int start = tokens[i].StartIndex;
			int length = i + 1 < tokens.Count ? tokens[i + 1].StartIndex - start : LastRunLength;

			if (length > 0 && StyleResolver.Resolve(tokens[i].Scopes).Foreground is SolidBrush { Color: var color })
				runs.Add(new LineColorRun(new TextRange(start, length), new ArgbColor(A: color.A, R: color.R, G: color.G, B: color.B)));
		}

		LineColorRun[] result = [.. runs];

		_lineColors.Add(tokens, result);

		return result;
	}

	/// <summary>
	/// Finds the lines that begin inside a string of the grammar, whose leading whitespace is part of the text
	/// of the string.
	/// </summary>
	/// <returns>
	/// The one-based numbers of those lines, which a conversion
	/// of indentation leaves alone through <see cref="IndentationConversionOptions.LiteralLineNumbers"/>, and a save pass takes
	/// through <see cref="Nickelony.CodeKit.Editor.Formatting.SavePassOptions.LiteralLineNumbers"/>;
	/// or <see langword="null"/> while the tokenizer has not reached every line of the document, because a line
	/// it has not read may begin inside a string, and <see langword="null"/> for good once the session is disposed.
	/// </returns>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A line begins inside a string when its first token carries a scope of a string (<c>string.*</c>), of a fenced
	/// or raw block of Markdown, or of a Python f-string.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The grammar of a language states its verbatim, raw and heredoc strings, template literals, docstrings and long
	/// strings with those scopes, so the lines they span are found whatever the language.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The result errs towards a line kept: a plain YAML scalar that continues on the next line, or an interpolation
	/// inside a string, counts as inside.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A language the grammar does not cover, or a literal it does not scope as a string, such as a preformatted
	/// element of HTML, needs a set from the host.
	/// </description>
	/// </item>
	/// <item><description>Call it on the thread of the view, after the tokenizer has caught up.</description></item>
	/// </list>
	/// </remarks>
	public IReadOnlySet<int>? GetLineNumbersInsideStrings()
	{
		if (Volatile.Read(ref _isDisposed) != 0)
			return null;

		int lineCount = LineList.GetNumberOfLines();
		var lineNumbers = new HashSet<int>();

		for (int lineIndex = 0; lineIndex < lineCount; lineIndex++)
		{
			List<TMToken>? tokens = Model.GetLineTokens(lineIndex);

			if (tokens is null || Model.IsLineInvalid(lineIndex))
				return null;

			// The first line begins in no string, and a line inside one starts with a token of the string, the whitespace in front of its text included.
			if (lineIndex > 0 && tokens.Count > 0 && tokens[0].StartIndex == 0 && tokens[0].Scopes.Any(IsStringScope))
				lineNumbers.Add(lineIndex + 1);
		}

		return lineNumbers;
	}

	private static bool IsStringScope(string scope)
	{
		return scope.StartsWith("string.", StringComparison.Ordinal)
			|| scope.StartsWith("markup.fenced_code", StringComparison.Ordinal)
			|| scope.StartsWith("markup.raw", StringComparison.Ordinal)
			|| scope.StartsWith("meta.fstring", StringComparison.Ordinal);
	}

	void IModelTokensChangedListener.ModelTokensChanged(ModelTokensChangedEvent e)
	{
		LineList.RevalidateAcrossChanges(e);

		if (Volatile.Read(ref _isDisposed) != 0 || LineColorsChanged is not { } handler)
			return;

		int firstLineIndex = int.MaxValue;
		int lastLineIndex = 0;

		// A notification without ranges, or with a zero-based one that TextMateSharp emits while it switches grammars, covers the whole document.
		if (e.Ranges is not { Count: > 0 } ranges || ranges.Any(range => range.FromLineNumber < 1))
		{
			firstLineIndex = 0;
			lastLineIndex = int.MaxValue - 1;
		}
		else
		{
			foreach (ModelRange range in ranges)
			{
				firstLineIndex = Math.Min(firstLineIndex, range.FromLineNumber - 1);
				lastLineIndex = Math.Max(lastLineIndex, range.ToLineNumber - 1);
			}
		}

		handler(this, new LineColorsChangedEventArgs(firstLineIndex, Math.Max(firstLineIndex, lastLineIndex)));
	}

	/// <summary>Stops tokenization and removes the session's colors from the view.</summary>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
			return;

		Colorizer.Dispose();
		Model.RemoveModelTokensChangedListener(this);
		Model.Dispose();

		// The line transformers belong to the view's thread, which a host may dispose the session off.
		var dispatcher = UiDispatcher.From(_textView.Dispatcher);

		if (dispatcher.CheckAccess())
			_textView.LineTransformers.Remove(Colorizer);
		else
			dispatcher.Post(() => _textView.LineTransformers.Remove(Colorizer));
	}
}
