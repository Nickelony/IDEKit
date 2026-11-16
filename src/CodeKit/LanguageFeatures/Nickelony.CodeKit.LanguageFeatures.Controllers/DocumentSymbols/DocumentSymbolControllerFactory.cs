using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;

/// <summary>Creates a <see cref="DocumentSymbolController"/> that follows the edits of an editor.</summary>
/// <remarks>
/// The controller reads the text of the editor and runs on its dispatcher, so it must be created
/// on the editor's thread.
/// </remarks>
public static class DocumentSymbolControllerFactory
{
	/// <summary>
	/// Creates a controller that asks <paramref name="provider"/> for the symbols of <paramref name="editor"/>
	/// after its edits settle.
	/// </summary>
	/// <param name="editor">The editor whose text the controller asks about.</param>
	/// <param name="documentUri">
	/// The document whose symbols the controller tracks: the URI that each request carries.
	/// </param>
	/// <param name="provider">The provider the controller asks.</param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request and hook failures.</param>
	/// <returns>
	/// The controller, which the caller disposes; disposal stops the controller from following the editor.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/> or <paramref name="provider"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>.
	/// </exception>
	/// <remarks>
	/// When the editor replaces its document, the controller clears its symbols and asks nothing more, so a host
	/// recreates it, as <see cref="DocumentSymbolController.HandleDocumentReplaced"/> says.
	/// </remarks>
	public static DocumentSymbolController Create(
		CodeEditor editor,
		DocumentUri documentUri,
		IDocumentSymbolProvider provider,
		DocumentSymbolControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);

		IUiDispatcher dispatcher = editor.Dispatcher;

		// The wiring subscribes to the editor, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		DocumentSymbolController? controller = null;

		void HandleTextChanged(object? sender, EventArgs e) => controller?.HandleTextChanged();

		// The requests carry the fixed id, so a replacement document retires the controller.
		void HandleDocumentReplaced(object? sender, EventArgs e)
		{
			editor.TextChanged -= HandleTextChanged;
			controller?.HandleDocumentReplaced();
		}

		void Detach()
		{
			editor.DocumentReplaced -= HandleDocumentReplaced;
			editor.TextChanged -= HandleTextChanged;
		}

		var hooks = new DocumentSymbolControllerHooks(GetText: () => editor.Text, Detach);

		editor.DocumentReplaced += HandleDocumentReplaced;
		editor.TextChanged += HandleTextChanged;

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
