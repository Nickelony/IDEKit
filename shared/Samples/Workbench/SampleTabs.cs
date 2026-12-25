using System.IO;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.Editor.Zoom;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.ColorThemes;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.EditorGroups;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
using Nickelony.Toolkit.Theming;
using Nickelony.Toolkit.Undo;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Documents.Views.Avalonia;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Documents.Views.Wpf;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Holds the editor tabs and the Markdown previews of the window, with the settings and the theme that they show.
/// </summary>
/// <remarks>
/// Every member runs on the UI thread. <see cref="Layout"/> owns which tab stands
/// in which group, the pinned tabs and the order of use, and <see cref="Closer"/> closes tabs by the close rules.
/// The panes themselves live in <see cref="Panes"/>, which the language servers and the project check read.
/// </remarks>
internal sealed class SampleTabs : IDisposable
{
	/// <summary>The reason an editing command gives when no tab is open.</summary>
	internal const string NoDocumentReason = "Open a document first.";

	// A view publishes its text once typing pauses this long, so the other views of its document follow while the user types.
	private static readonly TimeSpan s_publishDebounceDelay = TimeSpan.FromMilliseconds(300);

	private readonly string _rootFolderPath;
	private readonly ILogger _logger;
	private readonly IBookmarkStore _bookmarkStore;
	private readonly SampleDocuments _documents;
	private readonly IUiDispatcher _dispatcher;
	private readonly SampleStatusBar _statusBar;
	private readonly SamplePanels _panels;
	private readonly SampleProjectDiagnostics _projectDiagnostics;
	private readonly SampleServerSet _servers;
	private readonly SampleEditApplier _editApplier;

	private readonly SemaphoreSlim _openGate = new(1, 1);

	private readonly SampleThemeColors _themeColors = new();

	// The untitled documents that a closed tab carried away, which the next close awaits so a command answers once the name is free again.
	private readonly List<Task> _closes = [];

	// The recorders are kept beside the panes, because a pane is a record whose value would change with a member that is set after the pane exists.
	private readonly Dictionary<SamplePane, EditorUndoRecorder> _recorders = [];

	private SamplePane? _activePane;
	private bool _isExplorerFocused;
	private int _viewCount;

	// The built-in themes, and the themes that the import command read since.
	private ThemeCatalog<SampleTheme> _themes = SampleThemes.Catalog;

	/// <param name="panes">The set that holds the open panes, which the tabs add to and remove from.</param>
	/// <param name="rootFolderPath">The open folder, which a relative path of a command starts at.</param>
	/// <param name="settings">The settings that the editors start with.</param>
	/// <param name="logger">Receives the contained failures of the editor controllers.</param>
	/// <param name="bookmarkStore">Persists the bookmarks of every editor.</param>
	/// <param name="documents">The store that keeps the views of a document in step.</param>
	/// <param name="dispatcher">The dispatcher of the UI thread.</param>
	/// <param name="statusBar">Receives the messages of the tabs and the signal that the indentation changed.</param>
	/// <param name="panels">The lists that follow the active pane and every pane that opens.</param>
	/// <param name="projectDiagnostics">The check that runs again when a covered file changes.</param>
	/// <param name="servers">Supplies the language features that answer each document.</param>
	/// <param name="editApplier">Applies the workspace edits that the editors produce.</param>
	internal SampleTabs(
		SamplePaneSet panes,
		string rootFolderPath,
		SampleSettings settings,
		ILogger logger,
		IBookmarkStore bookmarkStore,
		SampleDocuments documents,
		IUiDispatcher dispatcher,
		SampleStatusBar statusBar,
		SamplePanels panels,
		SampleProjectDiagnostics projectDiagnostics,
		SampleServerSet servers,
		SampleEditApplier editApplier
	)
	{
		Panes = panes;
		Settings = settings;
		Theme = _themes.GetThemeOrDefault(settings.Theme);

		_rootFolderPath = rootFolderPath;
		_logger = logger;
		_bookmarkStore = bookmarkStore;
		_documents = documents;
		_dispatcher = dispatcher;
		_statusBar = statusBar;
		_panels = panels;
		_projectDiagnostics = projectDiagnostics;
		_servers = servers;
		_editApplier = editApplier;

		Layout = new EditorLayout(SampleDocuments.IdentityPolicy);

		Closer = new EditorTabCloser(
			Layout,
			isDirty: documents.Coordinator.IsDocumentDirty,
			confirmCloseAsync: (tab, cancellationToken) => ConfirmCloseAsync(tab, cancellationToken),
			dispatcher
		);

		Layout.TabClosed += HandleTabClosed;
		Layout.Changed += (_, _) => HandleLayoutChanged();
	}

	/// <summary>
	/// Raised after a tab opened, closed, moved, was pinned or took the place of another, so the window updates
	/// its tabs.
	/// </summary>
	internal event EventHandler? TabsChanged;

	/// <summary>
	/// Raised after <see cref="ActivePane"/> changed, for example when a navigation opened another document,
	/// so the window shows that pane.
	/// </summary>
	internal event EventHandler? ActivePaneChanged;

	/// <summary>Raised after <see cref="Theme"/> changed, so the window chrome can follow the editors.</summary>
	internal event EventHandler? ThemeChanged;

	/// <summary>
	/// The groups of the editor area, the tabs of each group, the pinned tabs and the order each group showed
	/// its tabs in.
	/// </summary>
	internal EditorLayout Layout { get; }

	/// <summary>
	/// Closes tabs by the close rules, and asks <see cref="ConfirmCloseAsync"/> before the last tab of an unsaved
	/// document goes.
	/// </summary>
	internal EditorTabCloser Closer { get; }

	/// <summary>
	/// Asks what to do with the unsaved changes of the document of a tab that is about to close, and saves or drops them.
	/// </summary>
	/// <remarks>The persister sets it, and without one a tab with unsaved changes stays open.</remarks>
	internal Func<EditorTab, CancellationToken, Task<EditorTabCloseDecision>> ConfirmCloseAsync { get; set; } =
		static (_, _) => Task.FromResult(EditorTabCloseDecision.Keep);

	/// <summary>The editor panes, in the order they opened.</summary>
	internal SamplePaneSet Panes { get; }

	/// <summary>
	/// The editor panes in the order the groups show them: group by group, each strip from its first tab.
	/// </summary>
	internal IReadOnlyList<SamplePane> OrderedPanes => [.. Layout.Groups.SelectMany(group => group.Tabs).Select(tab => tab.Tag).OfType<SamplePane>()];

	/// <summary>The Markdown previews, each a view of a document beside its editor.</summary>
	internal IReadOnlyList<MarkdownPreviewView> Previews =>
		[.. Layout.Groups.SelectMany(group => group.Tabs).Select(tab => tab.Tag).OfType<MarkdownPreviewView>()];

	/// <summary>The settings that the editors follow, which saving the settings file replaces.</summary>
	internal SampleSettings Settings { get; private set; }

	internal SampleTheme Theme { get; private set; }

	/// <summary>
	/// Whether the callbacks of views and documents have stopped changing the tabs, which the disposal of the workbench
	/// starts with.
	/// </summary>
	internal bool IsStopped { get; private set; }

	/// <summary>The back, forward and last-edit places of the open documents.</summary>
	internal SampleNavigationHistory History { get; } = new();

	/// <summary>
	/// The pane that the last navigation reached, which the command that follows a definition reads to tell
	/// where the caret is.
	/// </summary>
	internal SamplePane? NavigatedPane { get; set; }

	/// <summary>
	/// The pane that has the focus, which the editing commands act on and the lists follow,
	/// or <see langword="null"/> when no tab is open.
	/// </summary>
	internal SamplePane? ActivePane
	{
		get => _activePane;
		set
		{
			// The layout holds the tab that is shown, and its change moves the active pane, so an activation of an active pane changes nothing.
			if (value is not null && TabOf(value) is { } tab)
				Layout.Activate(tab);
		}
	}

	/// <summary>
	/// Whether the keyboard focus is in the file explorer, so that the undo and redo commands act on the history of the tree.
	/// </summary>
	/// <remarks>
	/// Otherwise, they act on the history of the document of <see cref="ActivePane"/>. The window sets it when the focus enters or leaves
	/// the explorer.
	/// </remarks>
	internal bool IsExplorerFocused
	{
		get => _isExplorerFocused;
		set
		{
			if (_isExplorerFocused == value)
				return;

			_isExplorerFocused = value;
			UpdateActiveHistory();
		}
	}

	/// <summary>Finds the tab of the layout that holds a pane or a preview.</summary>
	/// <returns>The tab, or <see langword="null"/> when no group holds the view.</returns>
	internal EditorTab? TabOf(object view) => Layout.Groups.SelectMany(group => group.Tabs).FirstOrDefault(tab => ReferenceEquals(tab.Tag, view));

	/// <summary>Shows a file in a tab: the tab that shows it already, or a new one in the active group.</summary>
	/// <param name="path">The file to show.</param>
	/// <param name="activate">Whether the tab becomes the active one.</param>
	/// <param name="encoding">
	/// The one encoding to read a file that no tab shows with, or <see langword="null"/> to try the candidates
	/// of the sample.
	/// </param>
	/// <param name="preview">
	/// Whether a new tab is the preview tab of the group, which the next preview replaces, as for a file that a click or a jump reached.
	/// </param>
	/// <remarks>
	/// When this is <see langword="false"/>, a tab that shows the file already is a tab to keep open from then on.
	/// A file that does not exist opens as a new, empty document, which a save creates. A file that a tab
	/// of another group shows is shown by that tab, so only a split puts one document in more than one group.
	/// Two opens of one file that overlap make one tab.
	/// </remarks>
	internal async Task<SamplePane> OpenAsync(string path, bool activate = true, TextEncoding? encoding = null, bool preview = false)
	{
		// An untitled document has no file to open: its tab is the only way to show it.
		if (SampleDocuments.IsUntitled(path))
		{
			SamplePane untitled = FindPane(path) ?? throw new IOException($"{SampleDocuments.DisplayNameOf(path)} is not open.");

			if (activate)
				ActivePane = untitled;

			return untitled;
		}

		path = Path.GetFullPath(path);

		SamplePane pane = await GetOrCreatePaneAsync(path, encoding, preview);

		if (activate)
			ActivePane = pane;

		return pane;
	}

	/// <summary>Creates an untitled document and shows it in a new tab, which becomes the active one.</summary>
	/// <remarks>
	/// The document has no file until a save as gives it one, and its tab closes with the document:
	/// the persister closes it.
	/// </remarks>
	internal async Task<SamplePane> NewUntitledAsync()
	{
		string documentId = _documents.CreateUntitled();
		SamplePane pane = CreatePane(documentId, text: string.Empty, instance: 1);

		try
		{
			await _documents.AttachAsync(documentId, pane.View);
			RecordUndo(pane);
		}
		catch
		{
			DisposePane(pane);
			await _documents.CloseAsync(documentId);

			throw;
		}

		Panes.Add(pane);
		Layout.Open(SampleDocuments.UriOf(documentId), tag: pane);

		return pane;
	}

	/// <summary>
	/// Shows a row of a list: it opens the file of the row when no tab shows it, activates its pane and selects
	/// the row's range.
	/// </summary>
	/// <returns><see langword="true"/> when the file could be shown; otherwise, <see langword="false"/>.</returns>
	internal async Task<bool> NavigateToAsync(SampleLocation location)
	{
		if (!File.Exists(location.DocumentId) && Panes.Find(location.DocumentId) is null)
		{
			_statusBar.Report($"{SampleDocuments.DisplayNameOf(location.DocumentId)} does not exist");
			return false;
		}

		// The jump joins the history once the target is shown, so a file that cannot be opened leaves the history as it was.
		using NavigationStep? jump = History.BeginJump(ActivePane);

		SamplePane pane = await OpenAsync(location.DocumentId, preview: true);

		// The pane may have become visible only now, so its layout runs before the location scrolls it.
		pane.Editor.UpdateLayout();

		int length = pane.Editor.Document.TextLength;
		int start = Math.Clamp(location.Range.Offset, 0, length);

		var selection = new TextRange(start, Math.Clamp(location.Range.Length, 0, length - start));

		pane.CodeEditor.ApplyLocation(
			new NavigationLocation(DocumentUri: SampleDocuments.UriOf(pane.FilePath), CaretOffset: start, selection)
		);

		NavigatedPane = pane;
		jump?.Complete();

		return true;
	}

	/// <summary>
	/// Shows a place of the navigation history: the tab of its document, opened when it is closed, with the caret
	/// and the selection of the place.
	/// </summary>
	/// <returns>
	/// <see langword="false"/> when the document is gone, or cannot be read, so the place cannot be shown.
	/// </returns>
	internal async Task<bool> ShowPlaceAsync(NavigationLocation place)
	{
		if (place.DocumentUri is not { } documentUri || SampleDocuments.DocumentIdOf(documentUri) is not { } documentId)
			return false;

		// A closed untitled document has nothing to open, and a file that is gone opens as a new empty document, which is no place.
		if (Panes.Find(documentId) is null && (SampleDocuments.IsUntitled(documentId) || !File.Exists(documentId)))
		{
			_statusBar.Report($"{SampleDocuments.DisplayNameOf(documentId)} is gone");
			return false;
		}

		SamplePane pane;

		try
		{
			pane = await OpenAsync(documentId, preview: true);
		}
		catch (IOException exception)
		{
			_statusBar.Report($"{SampleDocuments.DisplayNameOf(documentId)} cannot be read: {exception.Message}");
			return false;
		}

		// The pane may have become visible only now, so its layout runs before the place scrolls it.
		pane.Editor.UpdateLayout();
		pane.CodeEditor.ApplyLocation(place);

		NavigatedPane = pane;

		return true;
	}

	/// <summary>
	/// Opens the document of a pane in a second editor in a new group, which the store keeps in step with the first
	/// as either one is typed in.
	/// </summary>
	/// <param name="pane">The pane whose document the new group shows.</param>
	/// <param name="kind">Whether the new group stands to the right of the group of the pane or below it.</param>
	internal async Task<SamplePane?> SplitAsync(SamplePane? pane, EditorSplitDirection kind = EditorSplitDirection.Right) =>
		pane is null ? null : await SplitCoreAsync(pane, kind);

	/// <summary>
	/// Shows the document of a pane in the group beside the group of the pane.
	/// </summary>
	/// <remarks>It uses the view of that group when it has one, else a new view, in a new group to the right when no group stands beside.</remarks>
	internal async Task<SamplePane?> ShowToTheSideAsync(SamplePane pane)
	{
		if (TabOf(pane)?.Group is not { } group)
			return null;

		if (FindSideGroup(group) is not { } side)
			return await SplitCoreAsync(pane, EditorSplitDirection.Right);

		if (Layout.FindTab(SampleDocuments.UriOf(pane.FilePath), side)?.Tag is SamplePane shown)
		{
			ActivePane = shown;
			return shown;
		}

		SamplePane created = await CreateViewAsync(pane);

		Layout.Open(SampleDocuments.UriOf(created.FilePath), tag: created, group: side);

		return created;
	}

	/// <summary>Opens the rendered Markdown of a pane as a view of its document, which follows each edit.</summary>
	internal async Task<MarkdownPreviewView?> OpenPreviewAsync(SamplePane? pane)
	{
		if (pane?.Session.Kind != SampleDocumentKind.Markdown)
		{
			_statusBar.Report("Only a Markdown file has a preview");
			return null;
		}

		return await OpenPreviewCoreAsync(pane);
	}

	/// <summary>Closes a Markdown preview.</summary>
	internal void ClosePreview(MarkdownPreviewView preview)
	{
		if (TabOf(preview) is { } tab)
			Layout.Remove(tab);
	}

	/// <summary>
	/// Switches every editor and preview to the named theme of the catalog, which lists the imported themes
	/// beside the built-in ones.
	/// </summary>
	internal void SetTheme(string name)
	{
		Theme = _themes.GetThemeOrDefault(name);

		// The colors of an imported theme go into the resources first, so the editors that the theme restyles read them.
		_themeColors.Apply(Theme);

		foreach (SamplePane pane in Panes)
			pane.Session.ApplyTheme(Theme);

		foreach (MarkdownPreviewView preview in Previews)
			preview.ApplyTheme(Theme);

		ThemeChanged?.Invoke(this, EventArgs.Empty);
		_statusBar.Report($"Theme: {Theme.Name}");
	}

	/// <summary>
	/// Runs a command of the window by its id, which the window sets once its commands exist; a code lens runs
	/// its command through it.
	/// </summary>
	internal Action<string>? CommandRunner { get; set; }

	private void RunCommand(string commandId) => CommandRunner?.Invoke(commandId);

	/// <summary>Whether the editors ask for the inline completions of their language and draw them.</summary>
	internal bool InlineCompletionsEnabled { get; private set; } = true;

	/// <summary>Turns the inline completions of every editor off or on, and of the editors that open later.</summary>
	internal void ToggleInlineCompletions()
	{
		InlineCompletionsEnabled = !InlineCompletionsEnabled;

		foreach (SamplePane pane in Panes)
			pane.Session.InlineCompletionsEnabled = InlineCompletionsEnabled;

		_statusBar.Report(InlineCompletionsEnabled ? "Inline suggestions on" : "Inline suggestions off");
	}

	/// <summary>
	/// Whether the editors have the modern look that the sample toggles: the line height, the gutter, a smooth caret
	/// and smooth scrolling.
	/// </summary>
	internal bool ModernLookEnabled { get; private set; } = true;

	/// <summary>Turns the modern look of every editor off or on, and of the editors that open later.</summary>
	internal void ToggleModernLook()
	{
		ModernLookEnabled = !ModernLookEnabled;

		foreach (SamplePane pane in Panes)
			pane.Session.Look.IsModern = ModernLookEnabled;

		_statusBar.Report(ModernLookEnabled ? "Modern editor look on" : "Modern editor look off");
	}

	/// <summary>Whether the editors draw the inlay hints of their language.</summary>
	internal bool InlayHintsEnabled { get; private set; } = true;

	/// <summary>Shows or hides the inlay hints of every editor, and of the editors that open later.</summary>
	internal void ToggleInlayHints()
	{
		InlayHintsEnabled = !InlayHintsEnabled;

		foreach (SamplePane pane in Panes)
			pane.Session.InlayHintsEnabled = InlayHintsEnabled;

		_statusBar.Report(InlayHintsEnabled ? "Inlay hints on" : "Inlay hints off");
	}

	/// <summary>Whether the editors draw a swatch in front of each color of their language.</summary>
	internal bool DocumentColorsEnabled { get; private set; } = true;

	/// <summary>Shows or hides the color swatches of every editor, and of the editors that open later.</summary>
	internal void ToggleDocumentColors()
	{
		DocumentColorsEnabled = !DocumentColorsEnabled;

		foreach (SamplePane pane in Panes)
			pane.Session.DocumentColorsEnabled = DocumentColorsEnabled;

		_statusBar.Report(DocumentColorsEnabled ? "Color swatches on" : "Color swatches off");
	}

	/// <summary>Whether the editors write an edit of a name into its linked occurrences.</summary>
	internal bool LinkedEditingEnabled { get; private set; }

	/// <summary>Turns the linked editing of every editor on or off, and of the editors that open later.</summary>
	internal void ToggleLinkedEditing()
	{
		LinkedEditingEnabled = !LinkedEditingEnabled;

		foreach (SamplePane pane in Panes)
			pane.Session.LinkedEditingEnabled = LinkedEditingEnabled;

		_statusBar.Report(LinkedEditingEnabled ? "Linked editing on" : "Linked editing off");
	}

	/// <summary>
	/// Whether the editors draw the values of a stopped debugger at the end of the lines above the caret.
	/// </summary>
	internal bool InlineValuesEnabled { get; private set; }

	/// <summary>Turns the inline values of every editor on or off, and of the editors that open later.</summary>
	internal void ToggleInlineValues()
	{
		InlineValuesEnabled = !InlineValuesEnabled;

		foreach (SamplePane pane in Panes)
			pane.Session.InlineValuesEnabled = InlineValuesEnabled;

		_statusBar.Report(InlineValuesEnabled ? "Inline values on" : "Inline values off");
	}

	/// <summary>
	/// Whether the editors move a pasted block of lines to the indentation of the place it was pasted at.
	/// </summary>
	internal bool PasteReindentEnabled { get; private set; } = true;

	/// <summary>
	/// Turns the re-indentation of pasted text of every editor on or off, and of the editors that open later.
	/// </summary>
	internal void TogglePasteReindent()
	{
		PasteReindentEnabled = !PasteReindentEnabled;

		foreach (SamplePane pane in Panes)
			pane.Session.Editing.IsPasteReindentEnabled = PasteReindentEnabled;

		_statusBar.Report(PasteReindentEnabled ? "Re-indent on paste on" : "Re-indent on paste off");
	}

	/// <summary>Zooms the font of every editor by whole steps from the size of the active editor.</summary>
	/// <param name="steps">The steps to zoom by: positive to zoom in, negative to zoom out.</param>
	internal void Zoom(int steps) => SetFontSize(WheelZoomOptions.Default.Zoom(ActivePane?.Editor.FontSize ?? Settings.FontSize, steps));

	/// <summary>Gives every editor the font size of the settings again.</summary>
	internal void ResetZoom() => SetFontSize(Settings.FontSize);

	private void SetFontSize(double size)
	{
		foreach (SamplePane pane in Panes)
			pane.Editor.FontSize = size;

		_statusBar.Report($"Zoom: font size {size:0.#}");
	}

	// The editor that the wheel zoomed has its size already, so the others follow it.
	private void FollowZoom(TextEditor source)
	{
		foreach (SamplePane pane in Panes.Where(pane => !ReferenceEquals(pane.Editor, source)))
			pane.Editor.FontSize = source.FontSize;

		_statusBar.Report($"Zoom: font size {source.FontSize:0.#}");
	}

	/// <summary>Switches to the next theme of the catalog, and to the first after the last.</summary>
	internal void ToggleTheme()
	{
		IReadOnlyList<SampleTheme> themes = _themes.Themes;
		int current = themes.ToList().FindIndex(theme => theme.Name == Theme.Name);

		SetTheme(themes[(current + 1) % themes.Count].Name);
	}

	/// <summary>
	/// Writes the sample's Visual Studio Code theme files into the <c>themes</c> folder of the open folder.
	/// </summary>
	/// <remarks>
	/// It reads them, lists the themes in the catalog beside the built-in ones, and switches to the first.
	/// A file that cannot be read is reported with its place in the status bar, and the other themes still import.
	/// The catalog is built again from the built-in themes each time, so importing twice lists each theme once.
	/// </remarks>
	internal void ImportThemes()
	{
		var reader = new ColorThemeReader(_logger);
		List<SampleTheme> imported = [];

		foreach (string path in SampleThemeFiles.Write(Path.Combine(_rootFolderPath, SampleThemeFiles.FolderName)))
		{
			ColorThemeReadResult result = reader.ReadFile(path);

			if (!result.Succeeded)
			{
				ColorThemeIssue issue = result.Issue;
				_statusBar.Report($"{issue.FilePath}({issue.LineNumber},{issue.ColumnNumber}): {issue.Message}");

				continue;
			}

			imported.Add(SampleThemes.FromColorTheme(result.Theme));
		}

		if (imported.Count == 0)
			return;

		_themes = SampleThemes.CreateCatalog([.. SampleThemes.Catalog.Themes, .. imported]);

		SetTheme(imported[0].Name);
		_statusBar.Report($"Imported {string.Join(" and ", imported.Select(theme => theme.Name))}; Toggle theme shows each one");
	}

	/// <summary>
	/// Makes the editors follow new settings: the font size, the tab size where the text shows no indentation,
	/// and the hover delay.
	/// </summary>
	internal void ApplySettings(SampleSettings settings)
	{
		Settings = settings;

		foreach (SamplePane pane in Panes)
		{
			pane.Editor.FontSize = settings.FontSize;
			pane.Session.Editing.ApplyDetectedIndentation(settings.TabSize);
			pane.Session.ApplyHoverDelay(settings.HoverDelay);
		}

		// The tab size is the default of every tab that shows no indentation, so each tab detects again.
		_statusBar.NotifyIndentationChanged();
	}

	/// <summary>
	/// Makes the other views of the document of a pane follow its indentation, because each editor has options
	/// of its own.
	/// </summary>
	/// <remarks>
	/// The other views receive the converted text from the store, so only the indentation settings need to follow.
	/// </remarks>
	internal void ShareIndentation(SamplePane pane)
	{
		foreach (SamplePane other in Panes.Showing(pane.FilePath).Where(other => other != pane))
			other.Session.Editing.FollowIndentation(pane.Session.Editing);
	}

	// A command that acts on the editor says why it cannot run when no tab is open, and CommandRunCompleted carries that reason to the status line.
	internal SamplePane RequirePane() => ActivePane ?? throw new CommandUnavailableException(NoDocumentReason);

	internal string? FindNoDocumentReason() => ActivePane is null ? NoDocumentReason : null;

	internal string? FindPinReason() => FindNoDocumentReason() ?? (Layout.ActiveTab is { IsPinned: true } ? "The tab is pinned already." : null);

	internal string? FindKeepReason() =>
		FindNoDocumentReason() ?? (Layout.ActiveTab is { IsPreview: false } ? "The tab is open to stay already." : null);

	internal string? FindUnpinReason() => FindNoDocumentReason() ?? (Layout.ActiveTab is { IsPinned: false } ? "The tab is not pinned." : null);

	// A path names an open document, and no path means the active one. A document that is not open has no editor text to read. A relative path
	// starts at the open folder, because the working directory of the process means nothing to a caller.
	internal SamplePane RequireDocument(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
			return RequirePane();

		// An untitled document has no path, so a caller names it by the URI that the commands answer.
		if (SampleDocuments.IsUntitled(path))
			return Panes.Find(path) ?? throw new CommandUnavailableException($"{path} is not open.");

		string fullPath = ResolvePath(path);

		return Panes.Find(fullPath)
			?? throw new CommandUnavailableException($"{fullPath} is not open. Open it with {SampleCommandIds.OpenFile} first.");
	}

	/// <summary>Resolves a path that a caller gave against the open folder.</summary>
	/// <exception cref="CommandInvalidArgumentsException">The path is not a valid path.</exception>
	internal string ResolvePath(string path)
	{
		try
		{
			return Path.GetFullPath(path, _rootFolderPath);
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
		{
			throw new CommandInvalidArgumentsException($"{path} is not a valid path.", exception);
		}
	}

	/// <summary>
	/// Finds the tab that a command acts on: the tab of the named document, or the tab the active group shows
	/// when no document is named.
	/// </summary>
	/// <exception cref="CommandUnavailableException">No tab is open, or the named document is not open.</exception>
	internal EditorTab RequireTab(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
			return Layout.ActiveTab ?? throw new CommandUnavailableException(NoDocumentReason);

		return TabOf(RequireDocument(path)) ?? throw new CommandUnavailableException($"{path} is not open.");
	}

	/// <summary>Converts a tab to the answer a command gives for it: the path of its document and the title of the tab.</summary>
	internal static OpenedFile ToOpenedFile(EditorTab tab)
	{
		return tab.Tag switch
		{
			SamplePane pane => new OpenedFile(pane.FilePath, pane.Title),
			MarkdownPreviewView preview => new OpenedFile(preview.FilePath ?? string.Empty, preview.Title),
			_ => new OpenedFile(SampleDocuments.PathOf(tab.DocumentUri), SampleDocuments.DisplayNameOf(SampleDocuments.PathOf(tab.DocumentUri))),
		};
	}

	internal async Task<OpenedFile> SplitTabAsync(DocumentArguments arguments) => await SplitTabCoreAsync(arguments, EditorSplitDirection.Right);

	internal async Task<OpenedFile> SplitTabDownAsync(DocumentArguments arguments) => await SplitTabCoreAsync(arguments, EditorSplitDirection.Down);

	internal Task<OpenedFile> PinTabAsync(DocumentArguments arguments)
	{
		EditorTab tab = RequireTab(arguments.Path);

		Layout.Pin(tab);

		return Task.FromResult(ToOpenedFile(tab));
	}

	internal Task<OpenedFile> UnpinTabAsync(DocumentArguments arguments)
	{
		EditorTab tab = RequireTab(arguments.Path);

		Layout.Unpin(tab);

		return Task.FromResult(ToOpenedFile(tab));
	}

	internal Task<OpenedFile> KeepTabOpenAsync(DocumentArguments arguments)
	{
		EditorTab tab = RequireTab(arguments.Path);

		Layout.KeepOpen(tab);

		return Task.FromResult(ToOpenedFile(tab));
	}

	/// <summary>
	/// Shows the tab that the active group showed before the active one, or the one it showed least recently.
	/// </summary>
	/// <param name="step">
	/// What <see cref="EditorGroup.GetRecentTab"/> takes: 1 for the tab shown before, -1 for the one shown
	/// least recently.
	/// </param>
	internal Task<OpenedFile> ShowRecentTabAsync(int step)
	{
		EditorTab tab = Layout.ActivateRecent(step) ?? throw new CommandUnavailableException("Fewer than two tabs are open in the active group.");
		return Task.FromResult(ToOpenedFile(tab));
	}

	/// <summary>
	/// Awaits the close of the untitled documents that the last close carried away, so a command answers
	/// once their names are free.
	/// </summary>
	internal async Task AwaitClosesAsync()
	{
		Task[] pending = [.. _closes];

		_closes.Clear();

		await Task.WhenAll(pending);
	}

	internal async Task<OpenedFile> OpenPreviewTabAsync(DocumentArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		if (pane.Session.Kind != SampleDocumentKind.Markdown)
			throw new CommandUnavailableException($"{pane.Title} is not a Markdown file, and only a Markdown file has a preview.");

		MarkdownPreviewView preview = await OpenPreviewCoreAsync(pane);

		return new OpenedFile(pane.FilePath, preview.Title);
	}

	/// <summary>
	/// Makes the panes of a document that took another file follow it now, instead of when the view callback reaches
	/// the dispatcher.
	/// </summary>
	/// <param name="documentKey">The key of the document, which a rename and a save as keep.</param>
	internal void FollowRenamedDocument(DocumentKey documentKey)
	{
		foreach (SamplePane pane in Panes.Where(pane => pane.View.DocumentKey == documentKey).ToList())
			FollowRename(pane);
	}

	/// <summary>
	/// Removes the tab of a pane and disposes it, with no question about unsaved text; the group shows the tab used
	/// before it.
	/// </summary>
	internal void RemovePane(SamplePane pane)
	{
		if (TabOf(pane) is { } tab)
			Layout.Remove(tab);
	}

	/// <summary>Stops the callbacks of views and documents from changing the tabs.</summary>
	internal void Stop() => IsStopped = true;

	/// <summary>
	/// Disposes every pane, after the document store stopped, so no reload can touch an editor
	/// that is already disposed.
	/// </summary>
	public void Dispose()
	{
		Closer.Dispose();
		_openGate.Dispose();
		_themeColors.Dispose();

		foreach (SamplePane pane in Panes)
		{
			pane.Session.Dispose();
			pane.View.Dispose();
		}
	}

	private async Task<OpenedFile> SplitTabCoreAsync(DocumentArguments arguments, EditorSplitDirection kind)
	{
		SamplePane split = await SplitCoreAsync(RequireDocument(arguments.Path), kind);
		return new OpenedFile(split.FilePath, split.Title);
	}

	private async Task<SamplePane> SplitCoreAsync(SamplePane pane, EditorSplitDirection kind)
	{
		SamplePane split = await CreateViewAsync(pane);

		// The tab of the pane may have closed while the new view attached, and the view still shows the document in the active group then.
		if (TabOf(pane) is { } source)
			Layout.Split(source, kind, tag: split);
		else
			Layout.Open(SampleDocuments.UriOf(split.FilePath), tag: split);

		_statusBar.Report($"{split.Title} shows the same document beside the first view; type in either one");

		return split;
	}

	// Another view of the document of a pane, which the store keeps in step with the others, and which no group holds yet.
	private async Task<SamplePane> CreateViewAsync(SamplePane pane)
	{
		int instance = Panes.Showing(pane.FilePath).Max(other => other.Instance) + 1;

		SamplePane created = CreatePane(pane.FilePath, pane.Editor.Text, instance);
		await _documents.AttachAsync(pane.FilePath, created.View);
		RecordUndo(created);

		Panes.Add(created);

		return created;
	}

	// The group after another in the order of the layout, which is the one to its right or below it.
	private EditorGroup? FindSideGroup(EditorGroup group)
	{
		IReadOnlyList<EditorGroup> groups = Layout.Groups;

		for (int index = 0; index < groups.Count - 1; index++)
		{
			if (groups[index] == group)
				return groups[index + 1];
		}

		return null;
	}

	// A click that opens a preview and the double click that follows it ask for one file twice, so the second waits for the first and finds its tab.
	private async Task<SamplePane> GetOrCreatePaneAsync(string path, TextEncoding? encoding, bool preview)
	{
		await _openGate.WaitAsync();

		try
		{
			if (FindPane(path) is { } existing)
			{
				if (!preview && TabOf(existing) is { IsPreview: true } kept)
					Layout.KeepOpen(kept);

				return existing;
			}

			string text = await _documents.OpenAsync(path, encoding);
			SamplePane pane = CreatePane(path, text, instance: 1);

			await _documents.AttachAsync(path, pane.View);
			RecordUndo(pane);

			Panes.Add(pane);
			Layout.Open(documentUri: SampleDocuments.UriOf(path), tag: pane, activate: false, isPreview: preview);

			return pane;
		}
		finally
		{
			_ = _openGate.Release();
		}
	}

	private SamplePane? FindPane(string documentId) => Layout.FindTab(SampleDocuments.UriOf(documentId))?.Tag as SamplePane;

	private async Task<MarkdownPreviewView> OpenPreviewCoreAsync(SamplePane pane)
	{
		// The editor text becomes the document first, so the preview shows what the user sees.
		await _documents.PublishAsync(pane.FilePath);

		int number = ++_viewCount;

		var preview = new MarkdownPreviewView($"preview {number}", Theme);
		preview.DocumentRenamed += (_, _) => TabsChanged?.Invoke(this, EventArgs.Empty);
		await _documents.AttachAsync(pane.FilePath, preview);

		// A preview is a tab of a name of its own, so the tabs that show the document are its editors, and the close of the last editor of an
		// unsaved document asks the question however many previews stay open.
		var previewUri = DocumentUri.Untitled($"preview-{number}");

		if (TabOf(pane) is not { Group: { } group } source)
			Layout.Open(previewUri, tag: preview);
		else if (FindSideGroup(group) is { } side)
			Layout.Open(previewUri, tag: preview, group: side);
		else
			Layout.Split(tab: source, direction: EditorSplitDirection.Right, tag: preview, documentUri: previewUri);

		return preview;
	}

	// The tab of the layout is gone, so the view that it held goes with it, and an untitled document that no tab shows is closed.
	private void HandleTabClosed(object? sender, TabClosedEventArgs e)
	{
		switch (e.Tab.Tag)
		{
			case SamplePane pane:
				Panes.Remove(pane);
				DisposePane(pane);

				// An untitled document that no pane shows is gone with its tab, and nothing can open its places again.
				if (pane.IsUntitled && e.IsLastTabOfDocument)
				{
					History.Forget(SampleDocuments.UriOf(pane.FilePath));
					_closes.Add(_documents.CloseAsync(pane.FilePath));
				}

				break;

			case MarkdownPreviewView preview:
				_documents.Detach(preview);
				break;
		}
	}

	// The layout shows another tab, or another set of tabs, so the window follows, and the active pane follows what the layout shows.
	private void HandleLayoutChanged()
	{
		TabsChanged?.Invoke(this, EventArgs.Empty);

		var shown = Layout.ActiveTab?.Tag as SamplePane;

		// A preview in front leaves the editing commands on the pane they acted on while it is open, and the first open pane otherwise.
		if (shown is null && Layout.ActiveTab is not null)
		{
			shown =
				_activePane is { } current && TabOf(current) is not null ? current
				: OrderedPanes is [var first, ..] ? first
				: null;
		}

		if (shown == _activePane)
			return;

		_activePane = shown;
		_panels.Follow(shown);

		UpdateActiveHistory();

		// A tab the user chose is a place they went to, whether or not its editor took the keyboard focus.
		History.HandleActivated(shown);

		ActivePaneChanged?.Invoke(this, EventArgs.Empty);
	}

	// The undo and redo commands act on the history of the part that has the keyboard focus: the explorer, or else the document of the shown pane.
	private void UpdateActiveHistory()
	{
		// A window that closes takes the focus from its controls when the histories are gone already.
		if (IsStopped)
			return;

		UndoTracker tracker = _documents.Undo.UndoTracker;

		if (IsExplorerFocused && tracker.TryGetHistory(SampleExplorer.HistoryKey, out UndoHistory? explorer))
			tracker.ActiveHistory = explorer;
		else
			tracker.ActiveHistory = _activePane is null ? null : _documents.Undo.GetOrCreateHistory(SampleDocuments.UriOf(_activePane.FilePath));
	}

	private SamplePane CreatePane(string path, string text, int instance)
	{
		var editor = new TextEditor
		{
			FontFamily = new("Consolas, Menlo, monospace"),
			ShowLineNumbers = true,
			Text = text,
		};

		editor.FontSize = Settings.FontSize;

		var session = new SampleEditorSession(
			editor,
			documentId: path,
			Theme,
			bookmarkStore: _bookmarkStore,
			features: _servers.FeaturesFor(path),
			hoverDelay: Settings.HoverDelay,
			applyEditAsync: _editApplier.ApplyAsync,
			tryNavigateToOtherDocumentAsync: NavigateToDefinitionAsync,
			logger: _logger,
			OpenLinkAsync,
			RunCommand
		);

		session.LineStatus.Bind(path);

		session.Look.IsModern = ModernLookEnabled;

		session.InlayHintsEnabled = InlayHintsEnabled;
		session.InlineCompletionsEnabled = InlineCompletionsEnabled;
		session.DocumentColorsEnabled = DocumentColorsEnabled;
		session.LinkedEditingEnabled = LinkedEditingEnabled;
		session.InlineValuesEnabled = InlineValuesEnabled;

		session.Editing.IsPasteReindentEnabled = PasteReindentEnabled;
		session.Editing.Zoomed += (_, _) => FollowZoom(editor);

		// The text shows how it indents, and the tab size of the settings serves where it shows nothing.
		session.Editing.ApplyDetectedIndentation(Settings.TabSize);

		var view = new EditorDocumentView($"{path} #{++_viewCount}", editor, s_publishDebounceDelay);
		var pane = new SamplePane(editor, session, view, instance);

		// The user who types in a preview tab means to keep it, and the next preview would otherwise close it with the text.
		view.DirtyChanged += (_, _) =>
		{
			if (view.IsDirty && TabOf(pane) is { IsPreview: true } preview)
				Layout.KeepOpen(preview);
		};

		History.Attach(pane);

		// The change markers compare the editor with the text the store saved, so no save, reload or rename sets a baseline by hand.
		session.LineStatus.Follow(view);

		// The coordinator moves the view while a rename runs, so the pane follows once the rename is done.
		view.DocumentRenamed += (_, _) => _dispatcher.Post(() => FollowRename(pane));
		view.ConflictChanged += (_, _) => _dispatcher.Post(() => KeepTypedText(pane));

		_panels.Watch(pane);

		// An edit of a covered file changes what the project check finds, so the check runs again once the typing settles.
		editor.TextChanged += (_, _) =>
		{
			if (SampleProjectDiagnostics.Covers(pane.FilePath))
				_projectDiagnostics.HandleProjectChanged();
		};

		return pane;
	}

	private async Task<bool> NavigateToDefinitionAsync(DefinitionLocation location, CancellationToken cancellationToken)
	{
		// A location in the requesting document moves its caret in the binding, so this callback serves the other documents only.
		if (location.DocumentUri?.LocalPath is not { } documentId)
			return false;

		SamplePane pane = await OpenAsync(documentId, preview: true);
		int offset = TextLineMap.Build(pane.Editor.Text).GetOffset(location.NavigationStart);

		return await NavigateToAsync(new SampleLocation(string.Empty, pane.FilePath, new TextRange(offset, 0)));
	}

	// The sample opens the files that a link names in a tab; a URL of another scheme is for the host of a real editor to open.
	private async Task<bool> OpenLinkAsync(DocumentUri target, CancellationToken cancellationToken)
	{
		if (target.LocalPath is not { } documentId)
			return false;

		return await NavigateToAsync(new SampleLocation(string.Empty, documentId, new TextRange(0, 0)));
	}

	// Two views of one document changed the same lines before either published; as a reload conflict keeps the editor text, the view whose
	// publication came second keeps its side of those lines, every other change of both views stays, and the status line says so.
	private void KeepTypedText(SamplePane pane)
	{
		if (IsStopped || !pane.View.HasConflict)
			return;

		pane.View.KeepViewText();
		_statusBar.Report($"{pane.Title}: two views changed the same lines, and the later change replaced the side of the other view");
	}

	// The coordinator moved the view with the document, so the pane keeps its editor and view and rebuilds only the language session, whose
	// controllers serve one document URI.
	private void FollowRename(SamplePane pane)
	{
		if (
			IsStopped
			|| !Panes.Contains(pane)
			|| pane.View.DocumentUri?.LocalPath is not { } newPath
			|| SampleDocuments.PathComparer.Equals(newPath, pane.FilePath)
		)
		{
			return;
		}

		string oldDocumentId = pane.FilePath;

		pane.Session.FollowRename(newPath, _servers.FeaturesFor(newPath));

		History.FollowRename(pane, oldDocumentId);
		Layout.RenameDocument(SampleDocuments.UriOf(oldDocumentId), SampleDocuments.UriOf(newPath));

		_projectDiagnostics.HandleProjectChanged();
		TabsChanged?.Invoke(this, EventArgs.Empty);
	}

	// Records the changes of the editor of an attached pane in the undo history of its document, and routes the undo gestures of the editor to it.
	private void RecordUndo(SamplePane pane) => _recorders[pane] = _documents.RecordUndo(pane.View);

	private void DisposePane(SamplePane pane)
	{
		History.Detach(pane);

		if (_recorders.Remove(pane, out EditorUndoRecorder? recorder))
			recorder.Dispose();

		_documents.Detach(pane.View);

		pane.View.Dispose();
		pane.Session.Dispose();
	}
}
