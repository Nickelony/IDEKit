using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.Folding;
#if AVALONIAEDIT
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Folding;
using Nickelony.CodeKit.Editor.Wpf.Folding;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Folding;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Folding;

#endif

/// <summary>Creates a <see cref="FoldingController"/> that shows the folds of a text area in a folding margin.</summary>
/// <remarks>
/// The controller reads the text of the text area and runs on the text area's dispatcher, so it must be created on the text area's thread.
/// </remarks>
public static class FoldingControllerFactory
{
	/// <summary>
	/// Creates a controller that asks <paramref name="provider"/> after the edits of <paramref name="textArea"/> settle and folds there.
	/// </summary>
	/// <param name="textArea">The text area whose text the controller asks about and whose margin shows the folds.</param>
	/// <param name="documentId">The document whose folds the controller shows: the id that each request carries.</param>
	/// <param name="provider">The provider the controller asks.</param>
	/// <param name="configureMargin">
	/// Configures the folding margin, for example its pen, before the controller asks for the first folds, or <see langword="null"/> to keep
	/// its defaults.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request and hook failures.</param>
	/// <returns>The controller, which the caller disposes; disposal uninstalls the folding manager and removes the margin.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="documentId"/> or <paramref name="provider"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="documentId"/> is blank.</exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>, or the text area has no document or already has a folding manager.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The folds follow the edits made after an answer was shown, and a fold that a user collapsed stays collapsed when the next answer holds
	/// the same fold, so a fold keeps its state across edits as long as it starts at the same place. An empty answer removes every fold.
	/// </para>
	/// <para>
	/// When the text area replaces its document, the controller removes the folding manager and its margin and asks
	/// and shows nothing more, so a host recreates it, as <see cref="FoldingController.HandleDocumentReplaced"/> says.
	/// </para>
	/// </remarks>
	public static FoldingController Create(
		TextArea textArea,
		string documentId,
		IFoldingRangeProvider provider,
		Action<FoldingChevronMargin>? configureMargin = null,
		FoldingControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
		ArgumentNullException.ThrowIfNull(provider);

		var dispatcher = UiDispatcher.From(textArea.Dispatcher);

		// The wiring subscribes to the text area, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		var presenter = new FoldingPresenter(textArea, configureMargin);

		FoldingController? controller = null;
		TextDocument? document = null;

		void handleTextChanged(object? sender, EventArgs e) => controller?.HandleTextChanged();

		void attach(TextDocument? next)
		{
			if (document is not null)
				document.TextChanged -= handleTextChanged;

			document = next;

			if (document is not null)
				document.TextChanged += handleTextChanged;
		}

		// The requests carry the fixed id and the manager is valid for its own document only, so a replacement document retires both.
		void handleDocumentChanged(object? sender, EventArgs e)
		{
			attach(null);
			presenter.Dispose();
			controller?.HandleDocumentReplaced();
		}

		void detach()
		{
			textArea.DocumentChanged -= handleDocumentChanged;
			attach(null);
			presenter.Dispose();
		}

		var hooks = new FoldingControllerHooks(
			GetText: () => textArea.Document?.Text ?? string.Empty,
			presenter.ShowFolds,
			detach
		);

		textArea.DocumentChanged += handleDocumentChanged;
		attach(textArea.Document);

		try
		{
			controller = new FoldingController(documentId, provider, hooks, dispatcher, options, logger);
		}
		catch
		{
			// The controller takes over the wiring only when its constructor returns, so a constructor that throws leaves the release to this catch.
			detach();
			throw;
		}

		return controller;
	}
}
