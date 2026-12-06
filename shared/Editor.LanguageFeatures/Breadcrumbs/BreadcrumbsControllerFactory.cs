using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.Text;

#if AVALONIA

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;

#endif

/// <summary>
/// Creates a <see cref="BreadcrumbsController"/> that shows the symbol path of the caret of an editor
/// in a <see cref="BreadcrumbBar"/>.
/// </summary>
/// <remarks>
/// The controller must be created on the thread that owns the editor.
/// </remarks>
public static class BreadcrumbsControllerFactory
{
	/// <summary>
	/// Connects the caret of <paramref name="editor"/> and the symbols of <paramref name="symbols"/>
	/// to <paramref name="bar"/>.
	/// </summary>
	/// <param name="editor">
	/// The editor whose caret the path follows and which an activated symbol moves the caret of.
	/// </param>
	/// <param name="symbols">
	/// The controller that keeps the symbols of the document of the editor; the caller keeps it and disposes it.
	/// </param>
	/// <param name="bar">The bar that shows the path and raises the pick.</param>
	/// <param name="logger">An optional logger for hook failures.</param>
	/// <returns>The controller, which the caller disposes; disposal disconnects the caret and the bar.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="symbols"/> or <paramref name="bar"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>.
	/// </exception>
	/// <remarks>
	/// An activated symbol selects its name and focuses the editor, so the user types on where the symbol is.
	/// </remarks>
	public static BreadcrumbsController Create(CodeEditor editor, DocumentSymbolController symbols, BreadcrumbBar bar, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(symbols);
		ArgumentNullException.ThrowIfNull(bar);

		// The wiring subscribes to the editor and the bar, so the thread check comes first and a call from another thread touches nothing.
		editor.Dispatcher.VerifyAccess();

		BreadcrumbsController? controller = null;

		void HandleCaretMoved(object? sender, EventArgs e) => controller?.HandleCaretMoved(editor.CaretOffset);

		void HandleSymbolActivated(object? sender, SymbolActivatedEventArgs e) => controller?.Pick(e.Symbol);

		void MoveCaretTo(TextRange range)
		{
			if (!editor.HasDocument || range.EndOffset > editor.TextLength)
				return;

			editor.ApplyLocation(new NavigationLocation(DocumentUri: null, CaretOffset: range.Offset, Selection: range, PreferredLineNumber: null));
		}

		void Detach()
		{
			editor.CaretMoved -= HandleCaretMoved;
			bar.SymbolActivated -= HandleSymbolActivated;
		}

		editor.CaretMoved += HandleCaretMoved;
		bar.SymbolActivated += HandleSymbolActivated;

		try
		{
			controller = new BreadcrumbsController(symbols, new BreadcrumbsControllerHooks(bar.SetSegments, MoveCaretTo, Detach), logger);
		}
		catch
		{
			Detach();
			throw;
		}

		controller.HandleCaretMoved(editor.CaretOffset);

		return controller;
	}
}
