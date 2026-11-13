using System.IO;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Documents.Views.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Navigation;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Documents.Views.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Navigation;
#endif

namespace Nickelony.Samples;

/// <summary>Holds the editor tabs and the Markdown previews of the window, with the settings and the theme that they show.</summary>
/// <remarks>
/// Every member runs on the UI thread. The panes themselves live in <see cref="Panes"/>, which the language servers and the project check read.
/// </remarks>
internal sealed class SampleTabs
{
	/// <summary>The reason an editing command gives when no tab is open.</summary>
	internal const string NoDocumentReason = "Open a document first.";

	// A view publishes its text once typing pauses this long, so the other views of its document follow while the user types.
	private static readonly TimeSpan s_publishDelay = TimeSpan.FromMilliseconds(300);

	private readonly string _root;
	private readonly ILogger _logger;
	private readonly IBookmarkStore _bookmarkStore;
	private readonly SampleDocuments _documents;
	private readonly IUiDispatcher _dispatcher;
	private readonly SampleStatusBar _statusBar;
	private readonly SamplePanels _panels;
	private readonly SampleProjectDiagnostics _projectDiagnostics;
	private readonly SampleServerSet _servers;
	private readonly SampleEditApplier _editApplier;
	private readonly List<MarkdownPreviewView> _previews = [];

	private SamplePane? _activePane;
	private int _viewCount;

	/// <param name="panes">The set that holds the open panes, which the tabs add to and remove from.</param>
	/// <param name="root">The open folder, which a relative path of a command starts at.</param>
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
		string root,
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
		Theme = SampleThemes.Catalog.GetTheme(settings.Theme);

		_root = root;
		_logger = logger;
		_bookmarkStore = bookmarkStore;
		_documents = documents;
		_dispatcher = dispatcher;
		_statusBar = statusBar;
		_panels = panels;
		_projectDiagnostics = projectDiagnostics;
		_servers = servers;
		_editApplier = editApplier;
	}

	/// <summary>Raised after a tab opened, closed or took the place of another, so the window updates its tabs.</summary>
	internal event EventHandler? TabsChanged;

	/// <summary>
	/// Raised after <see cref="ActivePane"/> changed, for example when a navigation opened another document, so the window shows that pane.
	/// </summary>
	internal event EventHandler? ActivePaneChanged;

	/// <summary>Raised after <see cref="Theme"/> changed, so the window chrome can follow the editors.</summary>
	internal event EventHandler? ThemeChanged;

	/// <summary>The editor panes, in the order they opened.</summary>
	internal SamplePaneSet Panes { get; }

	/// <summary>The Markdown previews, each a view of a document beside its editor.</summary>
	internal IReadOnlyList<MarkdownPreviewView> Previews => _previews;

	/// <summary>The settings that the editors follow, which saving the settings file replaces.</summary>
	internal SampleSettings Settings { get; private set; }

	internal SampleTheme Theme { get; private set; }

	/// <summary>
	/// Whether the callbacks of views and documents have stopped changing the tabs, which the disposal of the workbench starts with.
	/// </summary>
	internal bool IsStopped { get; private set; }

	/// <summary>The back, forward and last-edit places of the open documents.</summary>
	internal SampleNavigationHistory History { get; } = new();

	/// <summary>The pane that the last navigation reached, which the command that follows a definition reads to tell where the caret is.</summary>
	internal SamplePane? NavigatedPane { get; set; }

	/// <summary>
	/// The pane that has the focus, which the editing commands act on and the lists follow, or <see langword="null"/> when no tab is open.
	/// </summary>
	internal SamplePane? ActivePane
	{
		get => _activePane;
		set
		{
			if (value == _activePane)
				return;

			_activePane = value;
			_panels.Follow(value);

			// A tab the person chose is a place they went to, whether or not its editor took the keyboard focus.
			History.HandleActivated(value);

			ActivePaneChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	/// <summary>
	/// The tabs of the second editor group: each preview, and each view that a split opened while an earlier view of its document is open.
	/// </summary>
	/// <remarks>
	/// A view shows beside the view it follows, so an edit in one shows in the other at once. The group stays empty when every tab
	/// would be in it, so closing the first views does not leave an empty group.
	/// </remarks>
	internal IReadOnlyList<object> TabsBeside
	{
		get
		{
			List<object> beside =
			[
				.. Panes.Where(pane => Panes.Any(other => other.Instance < pane.Instance && ShowSameDocument(other, pane))),
				.. _previews,
			];

			return beside.Count < Panes.Count + _previews.Count ? beside : [];
		}
	}

	/// <summary>Shows a file in a tab: the tab that shows it already, or a new one.</summary>
	/// <param name="path">The file to show.</param>
	/// <param name="activate">Whether the tab becomes the active one.</param>
	/// <param name="encoding">
	/// The one encoding to read a file that no tab shows with, or <see langword="null"/> to try the candidates of the sample.
	/// </param>
	/// <remarks>
	/// A file that does not exist opens as a new, empty document, which a save creates.
	/// </remarks>
	internal async Task<SamplePane> OpenAsync(string path, bool activate = true, TextEncoding? encoding = null)
	{
		// An untitled document has no file to open: its tab is the only way to show it.
		if (SampleDocuments.IsUntitled(path))
		{
			SamplePane untitled = Panes.Find(path) ?? throw new IOException($"{SampleDocuments.DisplayNameOf(path)} is not open.");

			if (activate)
				ActivePane = untitled;

			return untitled;
		}

		path = Path.GetFullPath(path);

		if (Panes.Find(path) is not { } pane)
		{
			string text = await _documents.OpenAsync(path, encoding);
			pane = CreatePane(path, text, instance: 1);
			await _documents.AttachAsync(path, pane.View);

			Panes.Add(pane);
			TabsChanged?.Invoke(this, EventArgs.Empty);
		}

		if (activate)
			ActivePane = pane;

		return pane;
	}

	/// <summary>Creates an untitled document and shows it in a new tab, which becomes the active one.</summary>
	/// <remarks>
	/// The document has no file until a save as gives it one, and its tab closes with the document: the persister releases it.
	/// </remarks>
	internal async Task<SamplePane> NewUntitledAsync()
	{
		string documentId = _documents.CreateUntitled();
		SamplePane pane = CreatePane(documentId, text: string.Empty, instance: 1);

		try
		{
			await _documents.AttachAsync(documentId, pane.View);
		}
		catch
		{
			DisposePane(pane);
			await _documents.ReleaseAsync(documentId);

			throw;
		}

		Panes.Add(pane);
		TabsChanged?.Invoke(this, EventArgs.Empty);
		ActivePane = pane;

		return pane;
	}

	/// <summary>Shows a row of a list: it opens the file of the row when no tab shows it, activates its pane and selects the row's range.</summary>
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

		SamplePane pane = await OpenAsync(location.DocumentId);

		// The pane may have become visible only now, so its layout runs before the location scrolls it.
		pane.Editor.UpdateLayout();

		int length = pane.Editor.Document.TextLength;
		int start = Math.Clamp(location.Range.Offset, 0, length);

		var selection = new TextRange(start, Math.Clamp(location.Range.Length, 0, length - start));

		pane.Editor.TextArea.ApplyLocation(
			new NavigationLocation(DocumentUri: SampleDocuments.UriOf(pane.FilePath), CaretOffset: start, selection, PreferredDocumentLine: null)
		);

		NavigatedPane = pane;
		jump?.Complete();

		return true;
	}

	/// <summary>Shows a place of the navigation history: the tab of its document, opened when it is closed, with the caret and the selection of the place.</summary>
	/// <returns><see langword="false"/> when the document is gone, or cannot be read, so the place cannot be shown.</returns>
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
			pane = await OpenAsync(documentId);
		}
		catch (IOException exception)
		{
			_statusBar.Report($"{SampleDocuments.DisplayNameOf(documentId)} cannot be read: {exception.Message}");
			return false;
		}

		// The pane may have become visible only now, so its layout runs before the place scrolls it.
		pane.Editor.UpdateLayout();
		pane.Editor.TextArea.ApplyLocation(place);

		NavigatedPane = pane;

		return true;
	}

	/// <summary>Opens the document of a pane in a second editor, which the store keeps in step with the first as either one is typed in.</summary>
	internal async Task<SamplePane?> SplitAsync(SamplePane? pane) => pane is null ? null : await SplitCoreAsync(pane);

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
		_documents.Detach(preview);
		_previews.Remove(preview);
		TabsChanged?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Switches every editor and preview to the named theme of <see cref="SampleThemes.Catalog"/>.</summary>
	internal void SetTheme(string name)
	{
		Theme = SampleThemes.Catalog.GetTheme(name);

		foreach (SamplePane pane in Panes)
			pane.Session.ApplyTheme(Theme);

		foreach (MarkdownPreviewView preview in _previews)
			preview.ApplyTheme(Theme);

		ThemeChanged?.Invoke(this, EventArgs.Empty);
		_statusBar.Report($"Theme: {Theme.Name}");
	}

	/// <summary>Runs a command of the window by its id, which the window sets once its commands exist; a code lens runs its command through it.</summary>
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

	/// <summary>Whether the editors draw the values of a stopped debugger at the end of the lines above the caret.</summary>
	internal bool InlineValuesEnabled { get; private set; }

	/// <summary>Turns the inline values of every editor on or off, and of the editors that open later.</summary>
	internal void ToggleInlineValues()
	{
		InlineValuesEnabled = !InlineValuesEnabled;

		foreach (SamplePane pane in Panes)
			pane.Session.InlineValuesEnabled = InlineValuesEnabled;

		_statusBar.Report(InlineValuesEnabled ? "Inline values on" : "Inline values off");
	}

	/// <summary>Switches to the other theme of the catalog.</summary>
	internal void ToggleTheme()
	{
		SampleTheme next = SampleThemes.Catalog.Themes.First(theme => theme.Name != Theme.Name);
		SetTheme(next.Name);
	}

	/// <summary>
	/// Makes the editors follow new settings: the font size, the tab size where the text shows no indentation, and the hover delay.
	/// </summary>
	internal void ApplySettings(SampleSettings settings)
	{
		Settings = settings;

		foreach (SamplePane pane in Panes)
		{
			pane.Editor.FontSize = settings.FontSize;
			pane.Session.Editing.DetectIndentation(settings.TabSize);
			pane.Session.ApplyHoverDelay(settings.HoverDelay);
		}

		// The tab size is the default of every tab that shows no indentation, so each tab detects again.
		_statusBar.NotifyIndentationChanged();
	}

	/// <summary>Makes the other views of the document of a pane follow its indentation, because each editor has options of its own.</summary>
	/// <remarks>
	/// The other views receive the converted text from the store, so only the indentation settings need to follow.
	/// </remarks>
	internal void ShareIndentation(SamplePane pane)
	{
		foreach (SamplePane other in Panes.Showing(pane.FilePath).Where(other => other != pane))
			other.Session.Editing.FollowIndentation(pane.Session.Editing);
	}

	// A command that acts on the editor says why it cannot run when no tab is open, and Ran carries that reason to the status line.
	internal SamplePane RequirePane() => ActivePane ?? throw new CommandUnavailableException(NoDocumentReason);

	internal string? FindNoDocumentReason() => ActivePane is null ? NoDocumentReason : null;

	// A path names an open document, and no path means the active one. A document that is not open has no editor text to read. A relative path
	// starts at the open folder, because the working folder of the process means nothing to a caller.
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
			return Path.GetFullPath(path, _root);
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
		{
			throw new CommandInvalidArgumentsException($"{path} is not a valid path.", exception);
		}
	}

	internal async Task<OpenedFile> SplitTabAsync(DocumentArguments arguments)
	{
		SamplePane split = await SplitCoreAsync(RequireDocument(arguments.Path));
		return new OpenedFile(split.FilePath, split.Title);
	}

	internal async Task<OpenedFile> OpenPreviewTabAsync(DocumentArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		if (pane.Session.Kind != SampleDocumentKind.Markdown)
			throw new CommandUnavailableException($"{pane.Title} is not a Markdown file, and only a Markdown file has a preview.");

		MarkdownPreviewView preview = await OpenPreviewCoreAsync(pane);

		return new OpenedFile(pane.FilePath, preview.Title);
	}

	/// <summary>Makes the panes of a document that took another file follow it now, instead of when the view callback reaches the dispatcher.</summary>
	/// <param name="documentKey">The key of the document, which a rename and a save as keep.</param>
	internal void FollowRenamedDocument(DocumentKey documentKey)
	{
		foreach (SamplePane pane in Panes.Where(pane => pane.View.DocumentKey == documentKey).ToList())
			FollowRename(pane);
	}

	/// <summary>Removes the tab of a pane and disposes it, and activates the tab that takes its place.</summary>
	internal void RemovePane(SamplePane pane)
	{
		int index = Panes.IndexOf(pane);

		if (index < 0)
			return;

		DisposePane(pane);
		Panes.RemoveAt(index);

		// An untitled document that no pane shows is gone with its tab, and nothing can open its places again.
		if (pane.IsUntitled && !Panes.Showing(pane.FilePath).Any())
			History.Forget(SampleDocuments.UriOf(pane.FilePath));

		TabsChanged?.Invoke(this, EventArgs.Empty);

		if (pane == _activePane)
			ActivePane = Panes.Count == 0 ? null : Panes[Math.Min(index, Panes.Count - 1)];
	}

	/// <summary>Stops the callbacks of views and documents from changing the tabs.</summary>
	internal void Stop() => IsStopped = true;

	/// <summary>Disposes every pane, after the document store stopped, so no reload can touch an editor that is already disposed.</summary>
	internal void Dispose()
	{
		foreach (SamplePane pane in Panes)
		{
			pane.Session.Dispose();
			pane.View.Dispose();
		}
	}

	private async Task<SamplePane> SplitCoreAsync(SamplePane pane)
	{
		int instance = Panes.Showing(pane.FilePath).Max(other => other.Instance) + 1;

		SamplePane split = CreatePane(pane.FilePath, pane.Editor.Text, instance);
		await _documents.AttachAsync(pane.FilePath, split.View);

		Panes.InsertAfter(pane, split);
		TabsChanged?.Invoke(this, EventArgs.Empty);
		ActivePane = split;
		_statusBar.Report($"{split.Title} shows the same document beside the first view; type in either one");

		return split;
	}

	private async Task<MarkdownPreviewView> OpenPreviewCoreAsync(SamplePane pane)
	{
		// The editor text becomes the document first, so the preview shows what the user sees.
		await _documents.PublishAsync(pane.FilePath);

		var preview = new MarkdownPreviewView($"preview {++_viewCount}", Theme);
		preview.DocumentRenamed += (_, _) => TabsChanged?.Invoke(this, EventArgs.Empty);
		await _documents.AttachAsync(pane.FilePath, preview);

		_previews.Add(preview);
		TabsChanged?.Invoke(this, EventArgs.Empty);

		return preview;
	}

	// The views of one document share its key through a rename, while their panes follow the new path one after the other, so the key tells
	// whether two panes show one document and the path only decides for a view that has no document yet. A tab that left its group during the
	// rename would come back blank.
	private static bool ShowSameDocument(SamplePane first, SamplePane second)
	{
		return first.View.DocumentKey is { } key && second.View.DocumentKey is { } otherKey
			? key == otherKey
			: SampleDocuments.PathComparer.Equals(first.FilePath, second.FilePath);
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
			navigateToDocumentAsync: NavigateToDefinitionAsync,
			logger: _logger,
			OpenLinkAsync,
			RunCommand
		);

		session.LineStatus.Bind(path);

		session.InlayHintsEnabled = InlayHintsEnabled;
		session.InlineCompletionsEnabled = InlineCompletionsEnabled;
		session.DocumentColorsEnabled = DocumentColorsEnabled;
		session.LinkedEditingEnabled = LinkedEditingEnabled;
		session.InlineValuesEnabled = InlineValuesEnabled;

		// The text shows how it indents, and the tab size of the settings serves where it shows nothing.
		session.Editing.DetectIndentation(Settings.TabSize);

		var view = new EditorDocumentView($"{path} #{++_viewCount}", editor, s_publishDelay);
		var pane = new SamplePane(editor, session, view, instance);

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

		SamplePane pane = await OpenAsync(documentId);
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

		_statusBar.Report(
			$"{pane.Title}: two views changed the same lines, and the later change replaced the side of the other view"
		);
	}

	// The coordinator moved the view with the document, so the pane keeps its editor and view and rebuilds only the language session, whose
	// controllers serve one document URI.
	private void FollowRename(SamplePane pane)
	{
		if (
			IsStopped
			|| Panes.IndexOf(pane) < 0
			|| pane.View.DocumentUri?.LocalPath is not { } newPath
			|| SampleDocuments.PathComparer.Equals(newPath, pane.FilePath)
		)
		{
			return;
		}

		string oldDocumentId = pane.FilePath;

		pane.Session.FollowRename(newPath, _servers.FeaturesFor(newPath));

		History.FollowRename(pane, oldDocumentId);

		_projectDiagnostics.HandleProjectChanged();
		TabsChanged?.Invoke(this, EventArgs.Empty);
	}

	private void DisposePane(SamplePane pane)
	{
		History.Detach(pane);

		_documents.Detach(pane.View);

		pane.View.Dispose();
		pane.Session.Dispose();
	}
}
