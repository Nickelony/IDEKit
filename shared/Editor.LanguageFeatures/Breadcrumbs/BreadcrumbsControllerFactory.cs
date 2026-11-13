using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.Text;
#if AVALONIAEDIT
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Editing;
#else
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Editing;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;

#endif

/// <summary>
/// Creates a <see cref="BreadcrumbsController"/> that shows the symbol path of a text area's caret in a <see cref="BreadcrumbBar"/>.
/// </summary>
/// <remarks>
/// The controller must be created on the thread that owns the text area.
/// </remarks>
public static class BreadcrumbsControllerFactory
{
	/// <summary>Connects the caret of <paramref name="textArea"/> and the symbols of <paramref name="symbols"/> to <paramref name="bar"/>.</summary>
	/// <param name="textArea">The text area whose caret the path follows and which a picked symbol moves the caret of.</param>
	/// <param name="symbols">The controller that keeps the symbols of the text area's document; the caller keeps it and disposes it.</param>
	/// <param name="bar">The bar that shows the path and raises the pick.</param>
	/// <param name="logger">An optional logger for hook failures.</param>
	/// <returns>The controller, which the caller disposes; disposal disconnects the caret and the bar.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="symbols"/> or <paramref name="bar"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A picked symbol selects its name and focuses the text area, so the user types on where the symbol is.
	/// </remarks>
	public static BreadcrumbsController Create(TextArea textArea, DocumentSymbolController symbols, BreadcrumbBar bar, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(symbols);
		ArgumentNullException.ThrowIfNull(bar);

		BreadcrumbsController? controller = null;

		void HandleCaretMoved(object? sender, EventArgs e) => controller?.HandleCaretMoved(textArea.Caret.Offset);

		void HandleSymbolPicked(object? sender, SymbolPickedEventArgs e) => controller?.Pick(e.Symbol);

		void MoveCaretTo(TextRange range)
		{
			if (textArea.Document is null || range.EndOffset > textArea.Document.TextLength)
				return;

			TextAreaEditorResolver.Resolve(textArea).ApplyLocation(
				new NavigationLocation(DocumentUri: null, CaretOffset: range.Offset, Selection: range, PreferredDocumentLine: null)
			);
		}

		void Detach()
		{
			textArea.Caret.PositionChanged -= HandleCaretMoved;
			bar.SymbolPicked -= HandleSymbolPicked;
		}

		textArea.Caret.PositionChanged += HandleCaretMoved;
		bar.SymbolPicked += HandleSymbolPicked;

		try
		{
			controller = new BreadcrumbsController(symbols, new BreadcrumbsControllerHooks(bar.ShowPath, MoveCaretTo, Detach), logger);
		}
		catch
		{
			Detach();
			throw;
		}

		controller.HandleCaretMoved(textArea.Caret.Offset);

		return controller;
	}
}
