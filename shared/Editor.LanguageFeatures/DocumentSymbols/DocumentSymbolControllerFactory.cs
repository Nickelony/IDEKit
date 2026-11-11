using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentSymbols;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentSymbols;

#endif

/// <summary>Creates a <see cref="DocumentSymbolController"/> that follows the edits of a text area.</summary>
/// <remarks>
/// The controller reads the text of the text area and runs on the text area's dispatcher, so it must be created on the text area's thread.
/// </remarks>
public static class DocumentSymbolControllerFactory
{
	/// <summary>
	/// Creates a controller that asks <paramref name="provider"/> for the symbols of <paramref name="textArea"/> after its edits settle.
	/// </summary>
	/// <param name="textArea">The text area whose text the controller asks about.</param>
	/// <param name="documentUri">The document whose symbols the controller tracks: the URI that each request carries.</param>
	/// <param name="provider">The provider the controller asks.</param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request and hook failures.</param>
	/// <returns>The controller, which the caller disposes; disposal stops the controller from following the text area.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="documentUri"/> or <paramref name="provider"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns <paramref name="textArea"/>.</exception>
	/// <remarks>
	/// When the text area replaces its document, the controller clears its symbols
	/// and asks nothing more, so a host recreates it, as <see cref="DocumentSymbolController.HandleDocumentReplaced"/> says.
	/// </remarks>
	public static DocumentSymbolController Create(
		TextArea textArea,
		DocumentUri documentUri,
		IDocumentSymbolProvider provider,
		DocumentSymbolControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);

		var dispatcher = UiDispatcher.From(textArea.Dispatcher);

		// The wiring subscribes to the text area, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		DocumentSymbolController? controller = null;
		TextDocument? document = null;

		void HandleTextChanged(object? sender, EventArgs e) => controller?.HandleTextChanged();

		void Attach(TextDocument? next)
		{
			if (document is not null)
				document.TextChanged -= HandleTextChanged;

			document = next;

			if (document is not null)
				document.TextChanged += HandleTextChanged;
		}

		// The requests carry the fixed id, so a replacement document retires the controller.
		void HandleDocumentChanged(object? sender, EventArgs e)
		{
			Attach(null);
			controller?.HandleDocumentReplaced();
		}

		void Detach()
		{
			textArea.DocumentChanged -= HandleDocumentChanged;
			Attach(null);
		}

		var hooks = new DocumentSymbolControllerHooks(GetText: () => textArea.Document?.Text ?? string.Empty, Detach);

		textArea.DocumentChanged += HandleDocumentChanged;
		Attach(textArea.Document);

		try
		{
			controller = new DocumentSymbolController(documentUri, provider, hooks, dispatcher, options, logger);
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
