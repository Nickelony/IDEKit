using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Editing;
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
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="provider">The provider that supplies the code actions for a request.</param>
	/// <param name="applyEditAsync">
	/// Applies the edit of the invoked action on the editor's thread and reports whether it did,
	/// as <see cref="CodeActionControllerHooks.ApplyEditAsync"/> does for the code actions of the caret.
	/// </param>
	/// <param name="logger">An optional logger for request failures.</param>
	/// <returns>The controller, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/>,
	/// <paramref name="provider"/> or <paramref name="applyEditAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>.
	/// </exception>
	public static DiagnosticQuickFixController Create(
		CodeEditor editor,
		DocumentUri documentUri,
		ICodeActionProvider provider,
		Func<WorkspaceEdit, CancellationToken, Task<bool>> applyEditAsync,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(applyEditAsync);

		IUiDispatcher dispatcher = editor.Dispatcher;

		// The source subscribes to the editor, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		return new DiagnosticQuickFixController(editor, documentUri, provider, applyEditAsync, dispatcher, logger);
	}
}
