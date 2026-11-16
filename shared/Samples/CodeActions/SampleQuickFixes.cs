using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Finds the quick fixes of a diagnostic that the pointer rests on, and shows them in a menu where the hover
/// of the diagnostic was.
/// </summary>
/// <remarks>
/// The hover of a diagnostic asks <see cref="Hooks"/> whether the diagnostic has quick fixes, and shows a row
/// that opens them when it has. The menu belongs to a controller of its own, so it never moves the caret or replaces
/// the actions of the light bulb, and it replaces its items in place when the quick fixes of the diagnostic change.
/// </remarks>
internal sealed class SampleQuickFixes : IDisposable
{
	private readonly DiagnosticQuickFixController _controller;
	private readonly CodeActionPresenter _presenter;

	/// <param name="editor">The editor whose diagnostics the quick fixes belong to.</param>
	/// <param name="provider">Answers the code-action requests.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="applyEditAsync">Applies an action's edit to every document it names.</param>
	/// <param name="logger">
	/// Receives the controller's contained failures, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleQuickFixes(
		TextEditor editor,
		ICodeActionProvider provider,
		DocumentUri documentUri,
		Func<WorkspaceEdit, Task> applyEditAsync,
		ILogger? logger = null
	)
	{
		_controller = DiagnosticQuickFixControllerFactory.Create(
			editor: editor.GetCodeEditor(),
			provider,
			documentUri,
			executeActionAsync: (action, _) => SampleCodeActions.ApplyAsync(action, applyEditAsync),
			logger
		);

		// The presenter's light-bulb margin stays out of the editor: this controller serves the hover, and the menu opens at the place of the popup.
		_presenter = new CodeActionPresenter(
			editor.TextArea,
			_controller.Controller,
			presentation: new CodeActionPresentationOptions { MenuOptions = CodeActionMenuOptions.Default with { RefreshesOpenMenu = true } }
		);

		Hooks = new HoverQuickFixHooks(HasQuickFixesAsync: _controller.RequestAsync, OpenQuickFixes: (_, anchor) => _presenter.TryOpenMenu(anchor));
	}

	/// <summary>The hooks that give the hover popup of a diagnostic its quick-fix row.</summary>
	internal HoverQuickFixHooks Hooks { get; }

	public void Dispose()
	{
		_presenter.Dispose();
		_controller.Dispose();
	}
}
