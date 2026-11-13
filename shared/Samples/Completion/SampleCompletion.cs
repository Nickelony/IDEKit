using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Drives the completion window of one editor: a letter typed in code schedules a request, and a trigger character of the provider asks at once.
/// </summary>
internal sealed class SampleCompletion : IDisposable
{
	private readonly CompletionScopeTracker? _scopes;

#if !AVALONIAEDIT
	// The look of the Markdown in the completion tooltip, which a theme switch replaces.
	private SampleTheme _theme;
#endif

	/// <param name="editor">The editor whose completion window the presenter shows.</param>
	/// <param name="provider">Answers the completion requests, and names its trigger characters.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="codeSyntax">
	/// Tells code from comments and strings, where a typed letter opens no window, or <see langword="null"/> to open it after any letter.
	/// </param>
	/// <param name="theme">The look of the Markdown in the completion tooltip, which only the WPF binding shows.</param>
	/// <param name="logger">Receives the controller's contained failures, or <see langword="null"/> to log nothing.</param>
	internal SampleCompletion(
		TextEditor editor,
		ICompletionProvider provider,
		DocumentUri documentUri,
		CommentSyntax? codeSyntax,
		SampleTheme theme,
		ILogger? logger = null
	)
	{
#if !AVALONIAEDIT
		_theme = theme;
#endif
		_scopes = codeSyntax is { } syntax ? new CompletionScopeTracker(editor.Document, syntax) : null;

		// A language server provider runs the command that its server attached to a committed item, after the commit applied the edits.
		CompletionItemAdapterHooks? itemHooks =
			provider is ICodeActionCommandRunner runner ? new CompletionItemAdapterHooks { RunCommandAsync = command => runner.TryRunAsync(command) } : null;

#if AVALONIAEDIT
		CompletionPresenterHooks hooks = new() { ItemAdapter = itemHooks };
#else
		// The documentation of a library function and of a server's item is Markdown, so the tooltip renders it as the hover does.
		CompletionPresenterHooks hooks = new() { BuildMarkdownContent = markdown => SampleMarkdown.Render(markdown, _theme), ItemAdapter = itemHooks };
#endif

		Presenter = new CompletionPresenter(
			textArea: editor.TextArea,
			// The kernel keeps the items that hold the typed letters as a subsequence, which the engine's own match would hide.
			presentation: new CompletionPresentationOptions { FiltersList = false },
			hooks,
			logger
		);

		Controller = CompletionControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri,
			provider,
			Presenter,
			hooks: new CompletionControllerHooks { ScopeAt = _scopes is null ? null : _scopes.ScopeAt },
			kernel: new CompletionSessionKernel(filter: CompletionFilter.FilterByFuzzyWord),
			logger: logger
		);
	}

	/// <summary>The presenter that owns the completion window.</summary>
	internal CompletionPresenter Presenter { get; }

	/// <summary>The controller that owns the requests and the presentation state.</summary>
	internal CompletionController Controller { get; }

	/// <summary>Asks the provider for items at the caret and shows the window when it answers any.</summary>
	internal Task<bool> RequestAsync() => Controller.RequestAsync();

#if !AVALONIAEDIT
	/// <summary>Switches the look of the Markdown that the next tooltip renders; the window and the tooltip follow the theme variant themselves.</summary>
	internal void ApplyTheme(SampleTheme theme) => _theme = theme;
#endif

	public void Dispose()
	{
		// The presenter goes after the controller, which never disposes it.
		Controller.Dispose();
		Presenter.Dispose();
		_scopes?.Dispose();
	}
}
