using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

/// <summary>Creates a <see cref="CodeActionController"/> that serves an editor.</summary>
/// <remarks>
/// The controller reads the caret, the selection, and the document of the editor and runs on its dispatcher,
/// so it must be created on the editor's thread. A host that shows the actions in the library's indicator margin
/// and menu creates a code-action presenter of its binding over the control of the same editor and over the controller.
/// </remarks>
public static class CodeActionControllerFactory
{
	/// <summary>Creates a controller that watches <paramref name="editor"/> and runs on its dispatcher.</summary>
	/// <param name="editor">The editor the controller serves.</param>
	/// <param name="provider">The provider that supplies the code actions for a request.</param>
	/// <param name="hooks">The host callbacks.</param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for request failures.</param>
	/// <returns>The controller, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/> or <paramref name="provider"/> is <see langword="null"/>, or a required hook
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>.
	/// </exception>
	public static CodeActionController Create(
		CodeEditor editor,
		ICodeActionProvider provider,
		CodeActionControllerHooks hooks,
		CodeActionControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(provider);

		IUiDispatcher dispatcher = editor.Dispatcher;

		// The source subscribes to the editor, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		var selectionSource = new CodeActionSelectionSource(editor);

		try
		{
			return new CodeActionController(selectionSource, provider, hooks, dispatcher, options, logger);
		}
		catch
		{
			// The controller takes over the source only when its constructor returns, so a constructor that throws leaves the release to this catch.
			selectionSource.Dispose();
			throw;
		}
	}
}
