using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;
#endif

namespace Nickelony.Samples;

/// <summary>Connects one editor to its language features through one collaborator per feature, which the folder of that feature holds.</summary>
internal sealed class SampleLanguageSession : IDisposable
{
	private readonly TextEditor _editor;
	private readonly SampleLanguageFeatures _features;
	private readonly DocumentUri _documentUri;
	private readonly ILogger? _logger;
	private readonly Func<DefinitionLocation, CancellationToken, Task<bool>>? _navigateToDocumentAsync;

	private DiagnosticsRenderer? _diagnosticsRenderer;
	private SampleTheme _theme;

	/// <param name="editor">The editor control the session serves.</param>
	/// <param name="features">The language-feature contracts that answer the editor's requests.</param>
	/// <param name="documentId">The identity of the edited document: its local file path.</param>
	/// <param name="breadcrumbBar">The bar of the editor that the session fills with the symbol path, and empties and hides on disposal.</param>
	/// <param name="theme">The look of the popups, the windows and the menus.</param>
	/// <param name="hoverDelay">How long the pointer rests over a name before its hover shows.</param>
	/// <param name="applyEditAsync">Applies a code action's edit to every document it names.</param>
	/// <param name="navigateToDocumentAsync">
	/// Shows a definition in another document, or <see langword="null"/> to report such a definition as not navigated.
	/// </param>
	/// <param name="logger">Receives the controllers' contained failures, or <see langword="null"/> to log nothing.</param>
	/// <param name="openLinkAsync">Opens the target of a document link, or <see langword="null"/> to report such a target as not opened.</param>
	/// <param name="runCommand">Runs a command of the window by its id, or <see langword="null"/> to run none.</param>
	internal SampleLanguageSession(
		TextEditor editor,
		SampleLanguageFeatures features,
		string documentId,
		BreadcrumbBar breadcrumbBar,
		SampleTheme theme,
		TimeSpan hoverDelay,
		Func<WorkspaceEdit, Task> applyEditAsync,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? navigateToDocumentAsync = null,
		ILogger? logger = null,
		Func<DocumentUri, CancellationToken, Task<bool>>? openLinkAsync = null,
		Action<string>? runCommand = null
	)
	{
		_editor = editor;
		_features = features;
		_documentUri = SampleDocuments.UriOf(documentId);
		_theme = theme;
		_logger = logger;
		_navigateToDocumentAsync = navigateToDocumentAsync;

		Diagnostics = SampleDiagnostics.Create(
			editor,
			features,
			documentUri: _documentUri,

			configureRenderer: renderer =>
			{
				_diagnosticsRenderer = renderer;
				SampleVisualPalettes.Create(theme).Apply(renderer);
			}
		);

		if (features.Completion is { } completion)
		{
			Completion = new SampleCompletion(
				editor,
				provider: completion,
				documentUri: _documentUri,
				codeSyntax: SampleEditingFeatures.CodeSyntaxOf(SampleFiles.KindOf(documentId)),
				theme,
				logger
			);
		}

		// The quick fixes of a diagnostic come from the code actions of the same provider, and have nothing to show without a diagnostic.
		if (features.CodeActions is { } quickFixProvider && Diagnostics is not null)
			QuickFixes = new SampleQuickFixes(editor, provider: quickFixProvider, documentUri: _documentUri, applyEditAsync, logger);

		// A diagnostic shows under the pointer without a hover provider, so a file that is only checked gets the popup too.
		if (features.Hover is not null || Diagnostics is not null)
		{
			Hover = new SampleHover(
				editor,
				provider: features.Hover,
				documentUri: _documentUri,
				findDiagnostic: offset => Diagnostics?.FindAt(offset),
				theme,
				restDelay: hoverDelay,
				navigateToDocumentAsync,
				logger,
				quickFixes: QuickFixes?.Hooks
			);
		}

		if (features.CodeActions is { } codeActions)
			CodeActions = new SampleCodeActions(editor, provider: codeActions, documentUri: _documentUri, applyEditAsync, logger);

		SignatureHelp = new SampleSignatureHelp(editor, provider: features.SignatureHelp, documentUri: _documentUri, theme, logger);

		SemanticTokens = features.SemanticTokens is null
			? null
			: new SampleSemanticTokens(editor, source: features.SemanticTokens, documentUri: _documentUri, theme, serverVersions: features.ServerVersions);

		// A Ctrl+click on a link opens it and one elsewhere navigates to the definition, whichever of the two attaches first.
		Links = features.DocumentLinks is null
			? null
			: new SampleDocumentLinks(editor, provider: features.DocumentLinks, documentUri: _documentUri, openAsync: openLinkAsync ?? NotOpened, logger);

		Hints = features.InlayHints is null ? null : new SampleInlayHints(editor, provider: features.InlayHints, documentUri: _documentUri, logger);

		InlineCompletions = features.InlineCompletions is null
			? null
			: new SampleInlineCompletions(
				editor,
				provider: features.InlineCompletions,
				documentUri: _documentUri,
				isPopupOpen: () => Completion?.Presenter.WindowPresenter.IsWindowOpen == true,
				logger
			);

		Lenses = features.CodeLenses is null
			? null
			: new SampleCodeLenses(editor, provider: features.CodeLenses, documentUri: _documentUri, runCommand: runCommand ?? (static _ => { }), logger);

		Colors = features.DocumentColors is null
			? null
			: new SampleColors(editor, provider: features.DocumentColors, documentUri: _documentUri, runCommand: runCommand ?? (static _ => { }), logger);

		Linked = features.LinkedEditing is null
			? null
			: new SampleLinkedEditing(editor, provider: features.LinkedEditing, documentUri: _documentUri, logger);

		Values = features.InlineValues is null
			? null
			: new SampleInlineValues(editor, provider: features.InlineValues, documentUri: _documentUri, logger);

		Definitions = new SampleDefinitionNavigation(
			editor,
			provider: features.Definitions,
			typeDefinitions: features.TypeDefinitions,
			declarations: features.Declarations,
			implementations: features.Implementations,
			documentUri: _documentUri,
			navigateToDocumentAsync,
			logger
		);

		References = new SampleReferenceSearch(editor, features.References, _documentUri);

		Hierarchy = new SampleHierarchy(editor, calls: features.CallHierarchy, types: features.TypeHierarchy, documentUri: _documentUri);
		Outline = new SampleOutline(editor, features.DocumentSymbols, _documentUri);

		// The breadcrumbs and the sticky scroll read the same symbols, so one controller asks for them.
		if (features.DocumentSymbols is { } documentSymbols)
		{
			Symbols = DocumentSymbolControllerFactory.Create(editor: editor.GetCodeEditor(), documentUri: _documentUri, provider: documentSymbols, logger: logger);
			Breadcrumbs = new SampleBreadcrumbs(editor, bar: breadcrumbBar, Symbols, logger);
			StickyScroll = new SampleStickyScroll(editor, Symbols, logger);
		}
		else
		{
			SampleBreadcrumbs.SetShown(breadcrumbBar, false);
		}

		Folding = features.Folding is null ? null : new SampleFolding(editor, provider: features.Folding, documentUri: _documentUri, theme, logger);
		Highlights = features.DocumentHighlights is null ? null : new SampleDocumentHighlights(editor, provider: features.DocumentHighlights, documentUri: _documentUri, logger);
		Selection = features.SelectionRanges is null ? null : new SampleSelectionRanges(editor, features.SelectionRanges, _documentUri);

		Formatting = new SampleFormatting(editor, provider: features.Formatting, rangeProvider: features.RangeFormatting, onTypeProvider: features.OnTypeFormatting, documentUri: _documentUri);
		Rename = new SampleRename(editor, features.Rename, _documentUri);
	}

	/// <summary>The completion window, or <see langword="null"/> when the features complete nothing.</summary>
	internal SampleCompletion? Completion { get; }

	/// <summary>The hover popup, or <see langword="null"/> when the features answer no hover and produce no diagnostic.</summary>
	internal SampleHover? Hover { get; private set; }

	internal SampleSignatureHelp SignatureHelp { get; }

	/// <summary>The light bulb and its menu, or <see langword="null"/> when the features offer no code action.</summary>
	internal SampleCodeActions? CodeActions { get; }

	/// <summary>
	/// The quick fixes that the hover of a diagnostic opens, or <see langword="null"/> when the features offer no code action or produce
	/// no diagnostic.
	/// </summary>
	internal SampleQuickFixes? QuickFixes { get; }

	/// <summary>The underlined diagnostics, or <see langword="null"/> when the features produce none.</summary>
	internal DiagnosticsController? Diagnostics { get; }

	/// <summary>The coloring of semantic tokens, or <see langword="null"/> when the features publish none.</summary>
	internal SampleSemanticTokens? SemanticTokens { get; }

	internal SampleDefinitionNavigation Definitions { get; }

	internal SampleReferenceSearch References { get; }

	/// <summary>Opens the call hierarchy and the type hierarchy of the symbol at the caret.</summary>
	internal SampleHierarchy Hierarchy { get; }

	internal SampleOutline Outline { get; }

	/// <summary>
	/// The symbols that the breadcrumbs and the sticky scroll share, or <see langword="null"/> when the features answer no symbols.
	/// </summary>
	private DocumentSymbolController? Symbols { get; }

	/// <summary>The bar of the symbol path above the editor, or <see langword="null"/> when the features answer no symbols.</summary>
	internal SampleBreadcrumbs? Breadcrumbs { get; }

	/// <summary>The pinned header lines over the editor's view, or <see langword="null"/> when the features answer no symbols.</summary>
	internal SampleStickyScroll? StickyScroll { get; }

	/// <summary>The folding margin, or <see langword="null"/> when the features answer no folding range.</summary>
	internal SampleFolding? Folding { get; }

	/// <summary>The marks of the symbol at the caret, or <see langword="null"/> when the features answer no highlights.</summary>
	internal SampleDocumentHighlights? Highlights { get; }

	/// <summary>The growing and shrinking of the selection, or <see langword="null"/> when the features answer no selection ranges.</summary>
	internal SampleSelectionRanges? Selection { get; }

	/// <summary>The underlined links, or <see langword="null"/> when the features answer no links.</summary>
	internal SampleDocumentLinks? Links { get; }

	/// <summary>The labels between the characters, or <see langword="null"/> when the features answer no inlay hints.</summary>
	internal SampleInlayHints? Hints { get; }

	/// <summary>The faded suggestion after the caret, or <see langword="null"/> when the features answer no inline completions.</summary>
	internal SampleInlineCompletions? InlineCompletions { get; }

	/// <summary>The lines of text above the declarations, or <see langword="null"/> when the features answer no code lenses.</summary>
	internal SampleCodeLenses? Lenses { get; }

	/// <summary>The swatches in front of the colors, or <see langword="null"/> when the features answer no document colors.</summary>
	internal SampleColors? Colors { get; }

	/// <summary>
	/// The edit of a name that goes into its linked occurrences, or <see langword="null"/> when the features answer no linked ranges.
	/// </summary>
	internal SampleLinkedEditing? Linked { get; }

	/// <summary>The values of a debugger at the end of the lines, or <see langword="null"/> when the features answer no inline values.</summary>
	internal SampleInlineValues? Values { get; }

	internal SampleFormatting Formatting { get; }

	internal SampleRename Rename { get; }

	/// <summary>
	/// Builds the hover again with another rest delay, which the hover controller takes when it is built; the other features keep running.
	/// </summary>
	internal void ApplyHoverDelay(TimeSpan hoverDelay)
	{
		if (Hover is null)
			return;

		Hover.Dispose();

		Hover = new SampleHover(
			editor: _editor,
			provider: _features.Hover,
			documentUri: _documentUri,
			findDiagnostic: offset => Diagnostics?.FindAt(offset),
			theme: _theme,
			restDelay: hoverDelay,
			navigateToDocumentAsync: _navigateToDocumentAsync,
			logger: _logger,
			quickFixes: QuickFixes?.Hooks
		);
	}

	private static Task<bool> NotOpened(DocumentUri target, CancellationToken cancellationToken) => Task.FromResult(false);

	/// <summary>Switches the look of every popup, window, menu and token color.</summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		_theme = theme;

		if (_diagnosticsRenderer is not null)
		{
			SampleVisualPalettes.Create(theme).Apply(_diagnosticsRenderer);

			// A pen assigned to the renderer does not redraw the view.
			_editor.TextArea.TextView.Redraw();
		}

#if !AVALONIAEDIT
		Completion?.ApplyTheme(theme);
#endif
		Hover?.ApplyTheme(theme);
		SignatureHelp.ApplyTheme(theme);
		SemanticTokens?.ApplyTheme(theme);
		Folding?.ApplyTheme(theme);
	}

	public void Dispose()
	{
		StickyScroll?.Dispose();
		Breadcrumbs?.Dispose();
		Symbols?.Dispose();
		Folding?.Dispose();
		Highlights?.Dispose();
		Selection?.Dispose();
		Links?.Dispose();
		Hints?.Dispose();
		InlineCompletions?.Dispose();
		Lenses?.Dispose();
		Colors?.Dispose();
		Linked?.Dispose();
		Values?.Dispose();
		Outline.Dispose();
		Definitions.Dispose();
		Formatting.Dispose();
		SemanticTokens?.Dispose();
		CodeActions?.Dispose();
		SignatureHelp.Dispose();
		Hover?.Dispose();
		QuickFixes?.Dispose();
		Completion?.Dispose();
		Diagnostics?.Dispose();
	}
}
