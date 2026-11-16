using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

/// <summary>Creates a <see cref="DiagnosticQuickFixController"/> that serves an editor.</summary>
/// <remarks>
/// The controller reads the document of the editor and runs on its dispatcher, so it must be created
/// on the editor's thread. A host that shows the quick fixes in a hover creates a code-action presenter of its binding
/// over <see cref="DiagnosticQuickFixController.Controller"/>.
/// </remarks>
public static class DiagnosticQuickFixControllerFactory
{
	/// <summary>Creates a controller that serves <paramref name="editor"/> and runs on its dispatcher.</summary>
	/// <param name="editor">The editor whose text the diagnostics address.</param>
	/// <param name="provider">The provider that supplies the code actions for a request.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="executeActionAsync">
	/// Applies the edit of the invoked action on the editor's thread,
	/// as <see cref="CodeActionControllerHooks.ExecuteActionAsync"/> does for the code actions of the caret.
	/// </param>
	/// <param name="logger">An optional logger for request failures.</param>
	/// <returns>The controller, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="provider"/>,
	/// <paramref name="documentUri"/> or <paramref name="executeActionAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>.
	/// </exception>
	public static DiagnosticQuickFixController Create(
		CodeEditor editor,
		ICodeActionProvider provider,
		DocumentUri documentUri,
		Func<CodeAction, CancellationToken, Task> executeActionAsync,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(executeActionAsync);

		IUiDispatcher dispatcher = editor.Dispatcher;

		// The source subscribes to the editor, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		return new DiagnosticQuickFixController(editor, provider, documentUri, executeActionAsync, dispatcher, logger);
	}
}
