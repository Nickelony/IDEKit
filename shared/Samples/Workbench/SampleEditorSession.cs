using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Wires the editor features of the Nickelony packages to one editor control that shows one document.
/// </summary>
internal sealed class SampleEditorSession : IDisposable
{
	private readonly Func<WorkspaceEdit, Task<bool>> _applyEditAsync;
	private readonly Func<DefinitionLocation, CancellationToken, Task<bool>>? _tryNavigateToOtherDocumentAsync;
	private readonly Func<DocumentUri, CancellationToken, Task<bool>>? _openLinkAsync;
	private readonly Action<string>? _runCommand;
	private readonly SampleCharacterMarks _characterMarks;

	private ISampleHighlighter? _highlighting;
	private readonly ILogger? _logger;

	private SampleTheme _theme;
	private TimeSpan _hoverDelay;

	private bool _inlayHintsEnabled = true;
	private bool _inlineCompletionsEnabled = true;
	private bool _documentColorsEnabled = true;
	private bool _linkedEditingEnabled;
	private bool _inlineValuesEnabled;

	/// <param name="editor">The editor control the session serves.</param>
	/// <param name="documentId">
	/// The identity of the document: its local file path, whose extension selects the highlighting.
	/// </param>
	/// <param name="theme">The look of the editor.</param>
	/// <param name="bookmarkStore">Persists the bookmarks of the editor.</param>
	/// <param name="features">The language features that answer the editor's requests.</param>
	/// <param name="hoverDelay">How long the pointer rests over a name before its hover shows.</param>
	/// <param name="applyEditAsync">Applies a code action's edit to every document it names.</param>
	/// <param name="tryNavigateToOtherDocumentAsync">
	/// Shows a definition in another document, or <see langword="null"/> to report such a definition as not navigated.
	/// </param>
	/// <param name="logger">
	/// Receives the contained failures of the controllers, or <see langword="null"/> to log nothing.
	/// </param>
	/// <param name="openLinkAsync">
	/// Opens the target of a document link, or <see langword="null"/> to report such a target as not opened.
	/// </param>
	/// <param name="runCommand">Runs a command of the window by its id, or <see langword="null"/> to run none.</param>
	internal SampleEditorSession(
		TextEditor editor,
		string documentId,
		SampleTheme theme,
		IBookmarkStore bookmarkStore,
		SampleLanguageFeatures features,
		TimeSpan hoverDelay,
		Func<WorkspaceEdit, Task<bool>> applyEditAsync,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateToOtherDocumentAsync = null,
		ILogger? logger = null,
		Func<DocumentUri, CancellationToken, Task<bool>>? openLinkAsync = null,
		Action<string>? runCommand = null
	)
	{
		Editor = editor;

		// The colors of the editor surface are keys of the editor theme, which follow the theme of the application.
		EditorSurface.ApplyStyle(editor);

		Kind = SampleFiles.KindOf(documentId);
		DocumentId = documentId;

		_applyEditAsync = applyEditAsync;
		_tryNavigateToOtherDocumentAsync = tryNavigateToOtherDocumentAsync;
		_openLinkAsync = openLinkAsync;
		_runCommand = runCommand;
		_logger = logger;
		_theme = theme;
		_hoverDelay = hoverDelay;
		_highlighting = CreateHighlighter(editor, Kind, theme);
		_characterMarks = new SampleCharacterMarks(editor);

		Breadcrumbs = new BreadcrumbBar { FontSize = 12.0, FileName = System.IO.Path.GetFileName(documentId) };
		Editing = new SampleEditingFeatures(editor, Kind) { LiteralLineNumbers = () => (_highlighting as TextMateHighlighter)?.LineNumbersInsideStrings };
		Search = new SampleSearch(editor);
		LineStatus = new SampleLineStatus(editor, bookmarkStore);
		Overview = new SampleOverview(editor, theme, LineStatus, Search);
		IndentationGuides = new SampleIndentationGuides(editor);
		BracketPairs = new SampleBracketPairs(editor, Kind);
		Look = new SampleEditorLook(editor, theme);
		Language = CreateLanguage(features);

		Overview.FollowDiagnostics(Language.Diagnostics);
		Overview.FollowColors(_highlighting);

		ApplyEditorColors(theme);
	}

	/// <summary>Whether the inlay hints are drawn, which the next language session of the editor keeps.</summary>
	internal bool InlayHintsEnabled
	{
		get => _inlayHintsEnabled;
		set
		{
			_inlayHintsEnabled = value;

			if (Language.Hints is { } hints)
				hints.IsEnabled = value;
		}
	}

	/// <summary>
	/// Whether the inline completions are asked for and drawn, which the next language session of the editor keeps.
	/// </summary>
	internal bool InlineCompletionsEnabled
	{
		get => _inlineCompletionsEnabled;
		set
		{
			_inlineCompletionsEnabled = value;

			if (Language.InlineCompletions is { } completions)
				completions.IsEnabled = value;
		}
	}

	/// <summary>
	/// Whether the swatches in front of the colors are drawn, which the next language session of the editor keeps.
	/// </summary>
	internal bool DocumentColorsEnabled
	{
		get => _documentColorsEnabled;
		set
		{
			_documentColorsEnabled = value;

			if (Language.Colors is { } colors)
				colors.IsEnabled = value;
		}
	}

	/// <summary>
	/// Whether an edit of a name goes into its linked occurrences, which the next language session of the editor keeps.
	/// </summary>
	internal bool LinkedEditingEnabled
	{
		get => _linkedEditingEnabled;
		set
		{
			_linkedEditingEnabled = value;

			if (Language.Linked is { } linked)
				linked.IsEnabled = value;
		}
	}

	/// <summary>
	/// Whether the values of a stopped debugger are drawn at the end of the lines, which the next language session
	/// of the editor keeps.
	/// </summary>
	internal bool InlineValuesEnabled
	{
		get => _inlineValuesEnabled;
		set
		{
			_inlineValuesEnabled = value;

			if (Language.Values is { } values)
				values.IsEnabled = value;
		}
	}

	/// <summary>Raised after <see cref="ReplaceLanguage"/> gave the editor another language session.</summary>
	internal event EventHandler? LanguageReplaced;

	internal SampleDocumentKind Kind { get; private set; }

	/// <summary>The identity of the document: its local file path, which a rename changes.</summary>
	internal string DocumentId { get; private set; }

	internal TextEditor Editor { get; }

	internal SampleEditingFeatures Editing { get; }

	internal SampleSearch Search { get; }

	internal SampleLineStatus LineStatus { get; }

	/// <summary>The overview ruler and the minimap, which the window puts beside the editor.</summary>
	internal SampleOverview Overview { get; }

	internal SampleIndentationGuides IndentationGuides { get; }

	internal SampleBracketPairs BracketPairs { get; }

	/// <summary>The modern look of the editor, which a command of the window turns on and off.</summary>
	internal SampleEditorLook Look { get; }

	/// <summary>
	/// The bar of the symbol path, which the window puts above the editor and the language session fills.
	/// </summary>
	internal BreadcrumbBar Breadcrumbs { get; }

	internal SampleLanguageSession Language { get; private set; }

	/// <summary>
	/// The features the language session was built from, which a server swap or a settings change builds the next
	/// one from.
	/// </summary>
	internal SampleLanguageFeatures Features { get; private set; } = SampleLanguageFeatures.None;

	/// <summary>
	/// Gives the editor other language features, for example a language server in place of the in-process providers.
	/// </summary>
	internal void ReplaceLanguage(SampleLanguageFeatures features)
	{
		Language.Dispose();
		Language = CreateLanguage(features);

		Overview.FollowDiagnostics(Language.Diagnostics);

		LanguageReplaced?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Follows the document to the path a rename gave it, and the editor keeps its text, undo, scroll and folds.
	/// </summary>
	/// <remarks>
	/// The controllers of a language session serve one document URI, so the session is rebuilt for the new path;
	/// a new extension also takes its own highlighting and editing rules.
	/// </remarks>
	internal void FollowRename(string documentId, SampleLanguageFeatures features)
	{
		DocumentId = documentId;
		LineStatus.FollowRename(documentId);
		SampleDocumentKind kind = SampleFiles.KindOf(documentId);

		if (kind != Kind)
		{
			Kind = kind;
			_highlighting?.Dispose();
			_highlighting = CreateHighlighter(Editor, kind, _theme);
			Overview.FollowColors(_highlighting);

			Editing.ApplyKind(kind);
			BracketPairs.ApplyKind(kind);
		}

		ReplaceLanguage(features);
		BracketPairs.Colorizer.MoveToEnd();
	}

	/// <summary>
	/// Applies a new hover delay to the hover alone, so the other features of the session keep running.
	/// </summary>
	internal void ApplyHoverDelay(TimeSpan hoverDelay)
	{
		if (hoverDelay == _hoverDelay)
			return;

		_hoverDelay = hoverDelay;
		Language.ApplyHoverDelay(hoverDelay);
	}

	/// <summary>Switches the editor, its highlighting and its popups to the theme.</summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		_theme = theme;
		ApplyEditorColors(theme);

		_highlighting?.ApplyTheme(theme);
		Language.ApplyTheme(theme);
	}

	public void Dispose()
	{
		Look.Dispose();
		Language.Dispose();
		LineStatus.Dispose();
		IndentationGuides.Dispose();
		BracketPairs.Dispose();
		_characterMarks.Dispose();
		Editing.Dispose();
		_highlighting?.Dispose();
	}

	private static ISampleHighlighter? CreateHighlighter(TextEditor editor, SampleDocumentKind kind, SampleTheme theme)
	{
		return kind switch
		{
			// The grammar of Lua is the file of the Languages folder; the grammars of the other languages come with TextMateSharp.
			SampleDocumentKind.Lua => SampleLanguages.Shared.GrammarOf(SampleLanguages.LuaId) is { } lua
				? new TextMateHighlighter(editor, lua, theme)
				: null,

			SampleDocumentKind.CSharp => new TextMateHighlighter(editor, "csharp", theme),
			SampleDocumentKind.VisualBasic => new TextMateHighlighter(editor, "vb", theme),
			SampleDocumentKind.Markdown => new TextMateHighlighter(editor, "markdown", theme),
			SampleDocumentKind.Json => new JsonHighlighter(editor, theme),
			_ => null,
		};
	}

	private SampleLanguageSession CreateLanguage(SampleLanguageFeatures features)
	{
		Features = features;

		var language = new SampleLanguageSession(
			Editor,
			features,
			DocumentId,
			breadcrumbBar: Breadcrumbs,
			theme: _theme,
			hoverDelay: _hoverDelay,
			applyEditAsync: _applyEditAsync,
			tryNavigateToOtherDocumentAsync: _tryNavigateToOtherDocumentAsync,
			logger: _logger,
			openLinkAsync: _openLinkAsync,
			runCommand: _runCommand
		);

		if (language.Hints is { } hints)
			hints.IsEnabled = _inlayHintsEnabled;

		if (language.InlineCompletions is { } completions)
			completions.IsEnabled = _inlineCompletionsEnabled;

		if (language.Colors is { } colors)
			colors.IsEnabled = _documentColorsEnabled;

		if (language.Linked is { } linked)
			linked.IsEnabled = _linkedEditingEnabled;

		if (language.Values is { } values)
			values.IsEnabled = _inlineValuesEnabled;

		return language;
	}

	private void ApplyEditorColors(SampleTheme theme)
	{
		Overview.ApplyTheme(theme);
		Look.ApplyTheme(theme);
	}
}
