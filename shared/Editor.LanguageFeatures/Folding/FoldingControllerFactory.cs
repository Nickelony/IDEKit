using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Folding;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Folding;
using Nickelony.CodeKit.Editor.Wpf.Folding;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Folding;

#endif // AVALONIA

/// <summary>
/// Creates a <see cref="FoldingController"/> that shows the folds of a text area in a folding margin.
/// </summary>
/// <remarks>
/// The controller reads the text of the text area and runs on the text area's dispatcher, so it must be created
/// on the text area's thread.
/// </remarks>
public static class FoldingControllerFactory
{
	/// <summary>
	/// Creates a controller that asks <paramref name="provider"/> after the edits of <paramref name="textArea"/> settle
	/// and folds there.
	/// </summary>
	/// <param name="textArea">
	/// The text area whose text the controller asks about and whose margin shows the folds.
	/// </param>
	/// <param name="documentUri">
	/// The document whose folds the controller shows: the URI that each request carries.
	/// </param>
	/// <param name="provider">The provider the controller asks.</param>
	/// <param name="configureMargin">
	/// Configures the folding margin, for example its pen, before the controller asks for the first folds,
	/// or <see langword="null"/> to keep its defaults.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request and hook failures.</param>
	/// <returns>
	/// The controller, which the caller disposes; disposal uninstalls the folding manager and removes the margin.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="documentUri"/> or <paramref name="provider"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>, or the text area has no document
	/// or already has a folding manager.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The folds follow the edits made after an answer was shown, and a fold that a user collapsed stays
	/// collapsed when the next answer holds the same fold, so a fold keeps its state across edits as long as it starts
	/// at the same place. An empty answer removes every fold.
	/// </para>
	/// <para>
	/// When the text area replaces its document, the controller removes the folding manager and its margin and asks
	/// and shows nothing more, so a host recreates it, as <see cref="FoldingController.HandleDocumentReplaced"/> says.
	/// </para>
	/// </remarks>
	public static FoldingController Create(
		TextArea textArea,
		DocumentUri documentUri,
		IFoldingRangeProvider provider,
		Action<FoldingChevronMargin>? configureMargin = null,
		FoldingControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);

		var dispatcher = UiDispatcher.From(textArea.Dispatcher);

		// The wiring subscribes to the text area, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		var presenter = new FoldingPresenter(textArea, configureMargin);

		FoldingController? controller = null;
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

		// The requests carry the fixed id and the manager is valid for its own document only, so a replacement document retires both.
		void HandleDocumentChanged(object? sender, EventArgs e)
		{
			Attach(null);
			presenter.Dispose();
			controller?.HandleDocumentReplaced();
		}

		void Detach()
		{
			textArea.DocumentChanged -= HandleDocumentChanged;
			Attach(null);
			presenter.Dispose();
		}

		var hooks = new FoldingControllerHooks(GetText: () => textArea.Document?.Text ?? string.Empty, presenter.ShowFolds, Detach);

		textArea.DocumentChanged += HandleDocumentChanged;
		Attach(textArea.Document);

		try
		{
			controller = new FoldingController(documentUri, provider, hooks, dispatcher, options, logger);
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
