using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

/// <summary>Finds and runs the quick fixes of one diagnostic, which need not be where the caret is.</summary>
/// <remarks>
/// <para>
/// A hover over a diagnostic away from the caret has the diagnostic and no caret context,
/// so the caret's controller cannot answer for it. This controller asks the provider for the <c>quickfix</c> actions
/// of the diagnostic's range, with that diagnostic in the request, and publishes them through <see cref="Controller"/>,
/// a <see cref="CodeActionController"/> whose context is the diagnostic. A presenter shows
/// them as it shows the caret's actions, and the controller's guards refuse a stale one, resolve one without an edit,
/// and run the command of one with an edit.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The diagnostic stays pinned until another diagnostic replaces it or the text changes, because a range addresses
/// the text it was reported for.
/// </description>
/// </item>
/// <item>
/// <description>
/// The controller reports the line the diagnostic starts on as its marked line,
/// and publishes nothing while no diagnostic is pinned.
/// </description>
/// </item>
/// <item><description>The controller and the editor must be used on the editor's thread.</description></item>
/// </list>
/// </remarks>
public sealed class DiagnosticQuickFixController : IDisposable
{
	private const string QuickFixKind = "quickfix";

	private readonly DiagnosticEditorContextSource _source;
	private readonly IUiDispatcher _dispatcher;
	private readonly DocumentUri _documentUri;

	private bool _isDisposed;

	/// <param name="editor">The editor whose text the diagnostics address.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="provider">The provider that supplies the code actions for a request.</param>
	/// <param name="applyEditAsync">
	/// Applies the edit of the invoked action, as <see cref="CodeActionControllerHooks.ApplyEditAsync"/> does.
	/// </param>
	/// <param name="dispatcher">The dispatcher of the editor's thread.</param>
	/// <param name="logger">An optional logger for request failures.</param>
	internal DiagnosticQuickFixController(
		CodeEditor editor,
		DocumentUri documentUri,
		ICodeActionProvider provider,
		Func<WorkspaceEdit, CancellationToken, Task<bool>> applyEditAsync,
		IUiDispatcher dispatcher,
		ILogger? logger
	)
	{
		_dispatcher = dispatcher;
		_documentUri = documentUri;
		_source = new DiagnosticEditorContextSource(editor);

		try
		{
			Controller = new CodeActionController(
				contextSource: _source,
				provider,
				hooks: new CodeActionControllerHooks(BuildRequest, applyEditAsync),
				dispatcher,
				logger: logger
			);
		}
		catch
		{
			// The controller takes over the source only when its constructor returns, so a constructor that throws leaves the release to this catch.
			_source.Dispose();
			throw;
		}
	}

	/// <summary>The controller that publishes the quick fixes of the pinned diagnostic.</summary>
	/// <remarks>
	/// A <c>DiagnosticQuickFixPresenter</c> of a binding shows its actions in a menu-only <c>CodeActionPresenter</c>.
	/// Its marked line is the line the pinned diagnostic starts on, so a host opens the menu at its own position,
	/// as <c>TryOpenMenu(Point)</c> does. The controller is owned and disposed by this one.
	/// </remarks>
	public CodeActionController Controller { get; }

	/// <summary>
	/// Pins a diagnostic and asks the provider for its quick fixes, which replace the actions of a diagnostic
	/// that was pinned before.
	/// </summary>
	/// <param name="diagnostic">
	/// The diagnostic to find the quick fixes of, whose range addresses the current text of the editor.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// A task that completes with <see langword="true"/> when the controller published at least one quick
	/// fix for the diagnostic; otherwise, <see langword="false"/> because the diagnostic has none, the request failed,
	/// or a newer diagnostic or an edit superseded it.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="diagnostic"/> is <see langword="null"/>; the returned task faults.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the editor's thread; the returned task faults.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the call or while the request ran; the returned task is canceled.
	/// A token that was canceled before the call pins nothing.
	/// </exception>
	/// <remarks>
	/// The caller starts the request and reads the answer when the task completes, so showing the diagnostic
	/// never waits for the provider. A failure of the provider is contained and logged, as the failure of the caret's
	/// controller is.
	/// </remarks>
	public async Task<bool> RequestAsync(Diagnostic diagnostic, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(diagnostic);

		if (_isDisposed)
			return false;

		_dispatcher.VerifyAccess();

		cancellationToken.ThrowIfCancellationRequested();

		_source.Pin(diagnostic);

		await Controller.RequestAsync(cancellationToken).ConfigureAwait(true);

		// A newer diagnostic or an edit unpinned this one while the provider worked, and the actions that stand belong to what replaced it.
		return !_isDisposed && ReferenceEquals(_source.Diagnostic, diagnostic) && Controller.HasActions;
	}

	/// <summary>Disposes the controller and releases the editor.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		Controller.Dispose();
	}

	private CodeActionRequest? BuildRequest(CodeActionEditorContext selection)
	{
		if (_source.Diagnostic is not { } diagnostic)
			return null;

		return new CodeActionRequest(_documentUri, selection.GetText(), diagnostic.Range) { Diagnostics = [diagnostic], Only = [QuickFixKind] };
	}
}
