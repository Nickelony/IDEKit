using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Offers the code actions of the selection of one editor in a light-bulb margin and its menu, and applies the chosen
/// action's edits.
/// </summary>
/// <remarks>
/// An action's edit can name other documents, so it goes to the document store,
/// as a rename's does; see <see cref="SampleDocuments.ApplyEditAsync"/>. The controller resolves an action
/// that a language server offered without an edit before the hook sees it, and refuses an action when the editor's
/// text differs from the text it was requested for, so the hook applies the edit as it is. The language server runs
/// the action's command after the hook returned, so an action with a command only has no edit for the hook to apply.
/// </remarks>
internal sealed class SampleCodeActions : IDisposable
{
	private readonly TextEditor _editor;
	private readonly DocumentUri _documentUri;
	private readonly Func<WorkspaceEdit, Task> _applyEditAsync;
	private readonly CodeActionController _controller;
	private readonly CodeActionPresenter _presenter;

	/// <param name="editor">The editor whose selection the actions apply to.</param>
	/// <param name="provider">Answers the code-action requests.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="applyEditAsync">Applies an action's edit to every document it names.</param>
	/// <param name="logger">
	/// Receives the controller's contained failures, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleCodeActions(
		TextEditor editor,
		ICodeActionProvider provider,
		DocumentUri documentUri,
		Func<WorkspaceEdit, Task> applyEditAsync,
		ILogger? logger = null
	)
	{
		_editor = editor;
		_documentUri = documentUri;
		_applyEditAsync = applyEditAsync;

		_controller = CodeActionControllerFactory.Create(
			editor: editor.GetCodeEditor(),
			provider,
			hooks: new CodeActionControllerHooks(BuildRequest, ExecuteActionAsync: ApplyAsync),
			logger: logger
		);

		_presenter = new CodeActionPresenter(
			editor.TextArea,
			_controller,
			presentation: new CodeActionPresentationOptions { MenuOptions = CodeActionMenuOptions.Default with { RefreshesOpenMenu = true } }
		);

		editor.TextArea.LeftMargins.Insert(0, _presenter.Margin);
	}

	/// <summary>Asks the provider for actions at the caret and opens the menu when it answers any.</summary>
	internal async Task<bool> OpenMenuAsync()
	{
		await _controller.RequestAsync();
		return _presenter.TryOpenMenu();
	}

	public void Dispose()
	{
		_editor.TextArea.LeftMargins.Remove(_presenter.Margin);

		_presenter.Dispose();
		_controller.Dispose();
	}

	private CodeActionRequest BuildRequest(CodeActionEditorContext selection) => new(_documentUri, selection.GetText(), selection.Range);

	/// <summary>Applies the edit of an action, which an action that carries only a command has none of.</summary>
	/// <param name="action">The action the controller handed to the hook.</param>
	/// <param name="applyEditAsync">Applies an edit to every document it names.</param>
	internal static Task ApplyAsync(CodeAction action, Func<WorkspaceEdit, Task> applyEditAsync) =>
		action.Edit is { } edit ? applyEditAsync(edit) : Task.CompletedTask;

	private Task ApplyAsync(CodeAction action, CancellationToken cancellationToken) => ApplyAsync(action, _applyEditAsync);
}
