using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.InlineValues;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.InlineValues;

#endif // AVALONIA

/// <summary>
/// Creates an <see cref="InlineValueController"/> that draws the inline values of the lines a text area shows.
/// </summary>
/// <remarks>
/// The controller reads the text and the lines of the text
/// area and runs on the text area's dispatcher, so it must be created on the text area's thread. It asks for values
/// only while <see cref="InlineValueController.Context"/> holds a stopped debugger.
/// </remarks>
public static class InlineValueControllerFactory
{
	/// <summary>
	/// The number of lines above and below the shown lines that a request covers, so a short scroll finds its values
	/// already drawn.
	/// </summary>
	public static int DefaultMarginLines { get; } = 30;

	/// <summary>
	/// Creates a controller that asks <paramref name="provider"/> for the values
	/// of the lines <paramref name="textArea"/> shows, and draws the answer at the end of the lines.
	/// </summary>
	/// <param name="textArea">
	/// The text area whose text and lines the controller asks about and whose text view draws the values.
	/// </param>
	/// <param name="documentUri">
	/// The document whose values the controller shows: the URI that each request carries.
	/// </param>
	/// <param name="provider">
	/// The provider the controller asks, which also makes the controller ask
	/// again when it implements <c>IFeatureRefreshSource</c>.
	/// </param>
	/// <param name="evaluateAsync">
	/// Asks the debugger for the content of a variable or the result of an expression,
	/// as <see cref="InlineValueControllerHooks.EvaluateAsync"/> says, or <see langword="null"/> to show the values
	/// of kind <see cref="InlineValueKind.Text"/> only.
	/// </param>
	/// <param name="configureGenerator">
	/// Configures the generator, for example its style, before the controller asks for the first values,
	/// or <see langword="null"/> to keep its defaults. A host keeps the generator to read the values on show
	/// with <see cref="InlineValueGenerator.Values"/>.
	/// </param>
	/// <param name="marginLines">
	/// The number of lines above and below the shown lines that a request covers,
	/// or <see langword="null"/> for <see cref="DefaultMarginLines"/>.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request, evaluation and hook failures.</param>
	/// <returns>The controller, which the caller disposes; disposal removes the generator from the text view.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="documentUri"/> or <paramref name="provider"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="marginLines"/> is negative.</exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>.
	/// </exception>
	/// <remarks>
	/// When the text area replaces its document, the controller removes the values and asks
	/// and shows nothing more, so a host recreates it, as <see cref="InlineValueController.HandleDocumentReplaced"/> says.
	/// </remarks>
	public static InlineValueController Create(
		TextArea textArea,
		DocumentUri documentUri,
		IInlineValueProvider provider,
		Func<InlineValue, CancellationToken, Task<string?>>? evaluateAsync = null,
		Action<InlineValueGenerator>? configureGenerator = null,
		int? marginLines = null,
		InlineValueControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);

		ArgumentOutOfRangeException.ThrowIfNegative(marginLines ?? 0);

		int margin = marginLines ?? DefaultMarginLines;

		var dispatcher = UiDispatcher.From(textArea.Dispatcher);

		// The wiring subscribes to the text area, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		TextView textView = textArea.TextView;
		var generator = new InlineValueGenerator(textView);

		configureGenerator?.Invoke(generator);

		InlineValueController? controller = null;
		TextDocument? document = null;

		void HandleTextChanged(object? sender, EventArgs e) => controller?.HandleTextChanged();

		void HandleVisualLinesChanged(object? sender, EventArgs e) => controller?.HandleViewportChanged();

		void Attach(TextDocument? next)
		{
			if (document is not null)
				document.TextChanged -= HandleTextChanged;

			document = next;

			if (document is not null)
				document.TextChanged += HandleTextChanged;
		}

		// The requests carry the fixed id and the generator anchors values in its own document, so a replacement document retires the wiring.
		void HandleDocumentChanged(object? sender, EventArgs e)
		{
			Attach(null);
			controller?.HandleDocumentReplaced();
		}

		void Detach()
		{
			textArea.DocumentChanged -= HandleDocumentChanged;
			textView.VisualLinesChanged -= HandleVisualLinesChanged;

			Attach(null);

			textView.ElementGenerators.Remove(generator);
			textView.LineTransformers.Remove(generator);

			textView.Redraw();
		}

		var hooks = new InlineValueControllerHooks
		{
			GetText = () => textArea.Document?.Text ?? string.Empty,
			GetVisibleRange = () => GetVisibleRange(textArea, margin),
			ShowValues = generator.SetValues,
			EvaluateAsync = evaluateAsync,
			Detach = Detach,
		};

		textView.ElementGenerators.Add(generator);
		textView.LineTransformers.Add(generator);

		textView.VisualLinesChanged += HandleVisualLinesChanged;
		textArea.DocumentChanged += HandleDocumentChanged;

		Attach(textArea.Document);

		try
		{
			controller = new InlineValueController(documentUri, provider, hooks, dispatcher, options, logger);
		}
		catch
		{
			// The controller takes over the wiring only when its constructor returns, so a constructor that throws leaves the release to this catch.
			Detach();
			throw;
		}

		return controller;
	}

	// The lines the text view built visual lines for are the lines on show, and a view that has not been laid out yet shows none.
	private static TextRange? GetVisibleRange(TextArea textArea, int marginLines)
	{
		TextDocument? document = textArea.Document;
		TextView textView = textArea.TextView;

		if (document is null || !textView.VisualLinesValid || textView.VisualLines.Count == 0)
			return null;

		int firstLine = Math.Max(1, textView.VisualLines[0].FirstDocumentLine.LineNumber - marginLines);
		int lastLine = Math.Min(document.LineCount, textView.VisualLines[^1].LastDocumentLine.LineNumber + marginLines);

		return TextRange.FromBounds(document.GetLineByNumber(firstLine).Offset, document.GetLineByNumber(lastLine).EndOffset);
	}
}
