using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Navigation;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using PointerModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentLinks;

#else
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using PointerModifiers = System.Windows.Input.ModifierKeys;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentLinks;

#endif // AVALONIA

/// <summary>
/// Creates a <see cref="DocumentLinkController"/> that underlines the links of a text area and opens
/// one on a modifier click.
/// </summary>
/// <remarks>
/// The controller reads the text of the text area and runs on the text area's dispatcher, so it must be created
/// on the text area's thread.
/// </remarks>
public static class DocumentLinkControllerFactory
{
	/// <summary>
	/// Creates a controller that asks <paramref name="provider"/> for the links of <paramref name="textArea"/>,
	/// underlines the answer, and opens the link under a click that holds <paramref name="modifiers"/>.
	/// </summary>
	/// <param name="textArea">
	/// The text area whose text the controller asks about and whose text view underlines the links.
	/// </param>
	/// <param name="documentUri">
	/// The document whose links the controller shows: the URI that each request carries.
	/// </param>
	/// <param name="provider">
	/// The provider the controller asks, which also resolves a link
	/// when it implements <see cref="IDocumentLinkResolver"/>.
	/// </param>
	/// <param name="tryOpenAsync">
	/// Opens the target of a link and reports whether it did. What opening means is the host's: a document in a tab,
	/// a URL in a browser.
	/// </param>
	/// <param name="configureColorizer">
	/// Configures the colorizer, for example its style, before the controller asks for the first links,
	/// or <see langword="null"/> to keep its defaults. A host keeps the colorizer to find the link at the caret
	/// with <see cref="DocumentLinkColorizer.FindAt"/>. The callback runs exactly once, synchronously, before
	/// <c>Create</c> returns.
	/// </param>
	/// <param name="modifiers">
	/// The modifier keys an opening click holds, and no others. Where the parameter accepts <see langword="null"/>,
	/// that value selects the platform's command modifier: Meta on macOS and Control elsewhere.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request, hook and opening failures.</param>
	/// <returns>
	/// The controller, which the caller disposes; disposal removes the colorizer from the text view and stops
	/// the click handling.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="documentUri"/>,
	/// <paramref name="provider"/> or <paramref name="tryOpenAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A click that holds the modifiers over a link opens it and is not passed on to the editor.
	/// The definition navigation of <c>AttachGoToDefinitionOnClick</c> leaves that click to the link whichever
	/// of the two attached first, so a Ctrl+click on a link opens the link and a Ctrl+click elsewhere navigates.
	/// </para>
	/// <para>
	/// When the text area replaces its document, the controller removes the links and then neither asks
	/// nor shows anything, so a host recreates it, as <see cref="DocumentLinkController.HandleDocumentReplaced"/> says.
	/// </para>
	/// </remarks>
	public static DocumentLinkController Create(
		TextArea textArea,
		DocumentUri documentUri,
		IDocumentLinkProvider provider,
		Func<DocumentUri, CancellationToken, Task<bool>> tryOpenAsync,
		Action<DocumentLinkColorizer>? configureColorizer = null,
#if AVALONIA
		PointerModifiers? modifiers = null,
#else
		PointerModifiers modifiers = PointerModifiers.Control,
#endif
		DocumentLinkControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(tryOpenAsync);

		var dispatcher = UiDispatcher.From(textArea.Dispatcher);

		// The wiring subscribes to the text area, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

#if AVALONIA
		PointerModifiers openingModifiers = modifiers ?? TextAreaNavigationExtensions.CommandModifiers(OperatingSystem.IsMacOS());
#else
		PointerModifiers openingModifiers = modifiers;
#endif

		var colorizer = new DocumentLinkColorizer(textArea.TextView);

		configureColorizer?.Invoke(colorizer);

		DocumentLinkController? controller = null;
		DocumentLinkPointerSession? pointer = null;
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

		// The requests carry the fixed id and the colorizer anchors links in its own document, so a replacement document retires the wiring.
		void HandleDocumentChanged(object? sender, EventArgs e)
		{
			Attach(null);
			controller?.HandleDocumentReplaced();
		}

		void Detach()
		{
			textArea.DocumentChanged -= HandleDocumentChanged;

			Attach(null);

			pointer?.Dispose();

			textArea.TextView.LineTransformers.Remove(colorizer);
			textArea.TextView.Redraw();
		}

		var hooks = new DocumentLinkControllerHooks
		{
			GetText = () => textArea.Document?.Text ?? string.Empty,
			ShowLinks = colorizer.SetLinks,
			TryOpenAsync = tryOpenAsync,
			Detach = Detach,
		};

		textArea.TextView.LineTransformers.Add(colorizer);

		textArea.DocumentChanged += HandleDocumentChanged;

		Attach(textArea.Document);

		try
		{
			controller = new DocumentLinkController(documentUri, provider, hooks, dispatcher, options, logger);
			pointer = new DocumentLinkPointerSession(textArea, colorizer, controller, modifiers: openingModifiers, logger: logger);
		}
		catch
		{
			// The controller takes over the wiring only when its constructor returns, so a constructor that throws leaves the release to this catch.
			Detach();
			controller?.Dispose();

			throw;
		}

		return controller;
	}
}
