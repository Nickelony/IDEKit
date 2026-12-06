using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentHighlights;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentHighlights;

#endif // AVALONIA

/// <summary>
/// Creates a <see cref="DocumentHighlightController"/> that draws the occurrences of the symbol at the caret
/// of a text area.
/// </summary>
/// <remarks>
/// The controller reads the text and the caret of the text area and runs on the text area's dispatcher,
/// so it must be created on the text area's thread.
/// </remarks>
public static class DocumentHighlightControllerFactory
{
	/// <summary>
	/// Creates a controller that asks <paramref name="provider"/> once the caret of <paramref name="textArea"/> rests,
	/// and draws the answer.
	/// </summary>
	/// <param name="textArea">
	/// The text area whose text and caret the controller asks about and whose text view draws the occurrences.
	/// </param>
	/// <param name="documentUri">
	/// The document whose occurrences the controller shows: the URI that each request carries.
	/// </param>
	/// <param name="provider">The provider the controller asks.</param>
	/// <param name="configureRenderer">
	/// Configures the renderer, for example its brushes, before the controller asks for the first occurrences,
	/// or <see langword="null"/> to keep its defaults. The callback runs exactly once, synchronously, before
	/// <c>Create</c> returns.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request and hook failures.</param>
	/// <returns>The controller, which the caller disposes; disposal removes the renderer from the text view.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="documentUri"/> or <paramref name="provider"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The occurrences follow the caret through the symbol and leave with it, and an edit removes them until the answer
	/// to the new text arrives.
	/// </para>
	/// <para>
	/// When the text area replaces its document, the controller removes the occurrences and asks and shows
	/// nothing more, so a host recreates it, as <see cref="DocumentHighlightController.HandleDocumentReplaced"/> says.
	/// </para>
	/// </remarks>
	public static DocumentHighlightController Create(
		TextArea textArea,
		DocumentUri documentUri,
		IDocumentHighlightProvider provider,
		Action<DocumentHighlightRenderer>? configureRenderer = null,
		DocumentHighlightControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);

		var dispatcher = UiDispatcher.From(textArea.Dispatcher);

		// The wiring subscribes to the text area, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		var renderer = new DocumentHighlightRenderer(textArea.TextView);

		configureRenderer?.Invoke(renderer);

		DocumentHighlightController? controller = null;
		TextDocument? document = null;

		void HandleTextChanged(object? sender, EventArgs e) => controller?.HandleTextChanged();

		void HandleCaretMoved(object? sender, EventArgs e) => controller?.HandleCaretMoved();

		void Attach(TextDocument? next)
		{
			if (document is not null)
				document.TextChanged -= HandleTextChanged;

			document = next;

			if (document is not null)
				document.TextChanged += HandleTextChanged;
		}

		// The requests carry the fixed id and the renderer draws ranges of its own document, so a replacement document retires the wiring.
		void HandleDocumentChanged(object? sender, EventArgs e)
		{
			Attach(null);
			controller?.HandleDocumentReplaced();
		}

		void Detach()
		{
			textArea.Caret.PositionChanged -= HandleCaretMoved;
			textArea.DocumentChanged -= HandleDocumentChanged;

			Attach(null);

			textArea.TextView.BackgroundRenderers.Remove(renderer);
			textArea.TextView.InvalidateLayer(renderer.Layer);
		}

		var hooks = new DocumentHighlightControllerHooks
		{
			GetText = () => textArea.Document?.Text ?? string.Empty,
			GetCaretOffset = () => textArea.Caret.Offset,
			ShowHighlights = renderer.SetHighlights,
			Detach = Detach,
		};

		textArea.TextView.BackgroundRenderers.Add(renderer);

		textArea.Caret.PositionChanged += HandleCaretMoved;
		textArea.DocumentChanged += HandleDocumentChanged;

		Attach(textArea.Document);

		try
		{
			controller = new DocumentHighlightController(documentUri, provider, hooks, dispatcher, options, logger);
		}
		catch
		{
			// The controller takes over the wiring only when its constructor returns, so a constructor that throws leaves the release to this catch.
			Detach();
			throw;
		}

		return controller;
	}
}
