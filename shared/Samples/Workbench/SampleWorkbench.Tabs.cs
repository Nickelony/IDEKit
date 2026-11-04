using System.IO;
using Nickelony.Toolkit.Commands;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
#if AVALONIAEDIT
using AvaloniaEdit;
#else
using ICSharpCode.AvalonEdit;
#endif

namespace Nickelony.Samples;

// The tabs of the window: the editor panes, the previews that follow them, and the theme they share.
internal sealed partial class SampleWorkbench
{
	// A view publishes its text once typing pauses this long, so the other views of its document follow while the user types.
	private static readonly TimeSpan s_publishDelay = TimeSpan.FromMilliseconds(300);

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
				.. _panes.Where(pane => _panes.Any(other => other.Instance < pane.Instance && ShowSameDocument(other, pane))),
				.. _previews,
			];

			return beside.Count < _panes.Count + _previews.Count ? beside : [];
		}
	}

	/// <summary>The pane of the sample script, which opens with the window.</summary>
	/// <exception cref="InvalidOperationException">The tab of the script is closed.</exception>
	internal SamplePane LuaPane => FindPane(Files.LuaPath) ?? throw new InvalidOperationException("The tab of the sample script is closed.");

	/// <summary>The pane of the settings file, which opens with the window.</summary>
	/// <exception cref="InvalidOperationException">The tab of the settings file is closed.</exception>
	internal SamplePane SettingsPane => FindPane(Files.SettingsPath) ?? throw new InvalidOperationException("The tab of the settings is closed.");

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
		path = Path.GetFullPath(path);

		if (FindPane(path) is not { } pane)
		{
			string text = await _documents.OpenAsync(path, encoding);
			pane = CreatePane(path, text, instance: 1);
			await _documents.AttachAsync(path, pane.View);

			_panes.Add(pane);
			TabsChanged?.Invoke(this, EventArgs.Empty);
		}

		if (activate)
			ActivePane = pane;

		return pane;
	}

	/// <summary>Shows a file in a tab as the explorer does, and reports a failure in the status line with the failure code of the store.</summary>
	/// <param name="path">The file to show.</param>
	internal Task OpenFromExplorerAsync(string path) => Runner.RunAsync(CommandRunRequest.Create(SampleCommandIds.OpenFile, new OpenFileArguments(path)));

	/// <summary>Opens the document of a pane in a second editor, which the store keeps in step with the first as either one is typed in.</summary>
	internal async Task<SamplePane?> SplitAsync(SamplePane? pane) => pane is null ? null : await SplitCoreAsync(pane);

	/// <summary>Opens the rendered Markdown of a pane as a view of its document, which follows each edit.</summary>
	internal async Task<MarkdownPreviewView?> OpenPreviewAsync(SamplePane? pane)
	{
		if (pane?.Session.Kind != SampleDocumentKind.Markdown)
		{
			Report("Only a Markdown file has a preview");
			return null;
		}

		return await OpenPreviewCoreAsync(pane);
	}

	private async Task<SamplePane> SplitCoreAsync(SamplePane pane)
	{
		int instance = _panes.Where(other => SampleDocuments.PathComparer.Equals(other.FilePath, pane.FilePath)).Max(other => other.Instance) + 1;

		SamplePane split = CreatePane(pane.FilePath, pane.Editor.Text, instance);
		await _documents.AttachAsync(pane.FilePath, split.View);

		_panes.Insert(_panes.IndexOf(pane) + 1, split);
		TabsChanged?.Invoke(this, EventArgs.Empty);
		ActivePane = split;
		Report($"{split.Title} shows the same document beside the first view; type in either one");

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

	private async Task<OpenedFile> SplitTabAsync(DocumentArguments arguments)
	{
		SamplePane split = await SplitCoreAsync(RequireDocument(arguments.Path));

		return new OpenedFile(split.FilePath, split.Title);
	}

	private async Task<OpenedFile> OpenPreviewTabAsync(DocumentArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		if (pane.Session.Kind != SampleDocumentKind.Markdown)
			throw new CommandUnavailableException($"{pane.Title} is not a Markdown file, and only a Markdown file has a preview.");

		MarkdownPreviewView preview = await OpenPreviewCoreAsync(pane);

		return new OpenedFile(pane.FilePath, preview.Title);
	}

	/// <summary>Closes a tab, first asking what to do with unsaved changes when no other tab shows the document.</summary>
	/// <returns>
	/// <see langword="true"/> when the tab closed; otherwise, <see langword="false"/> because the answer or a failed save kept it open.
	/// </returns>
	/// <remarks>
	/// A tab that stays open says why in the status line.
	/// </remarks>
	internal async Task<bool> CloseAsync(SamplePane pane)
	{
		if (await CloseCoreAsync(pane) is not { } reason)
			return true;

		Report(reason);

		return false;
	}

	// Answers why the tab stays open, or null when it closed, so a caller chooses how the reason reaches the user.
	private async Task<string?> CloseCoreAsync(SamplePane pane)
	{
		bool isLastView = !_panes.Any(other => other != pane && SampleDocuments.PathComparer.Equals(other.FilePath, pane.FilePath));

		if (isLastView && pane.View.IsDirty)
		{
			switch (await DecideSaveAsync(pane))
			{
				case SampleSaveDecision.Cancel:
					return $"{pane.Title} stays open: its unsaved changes were kept.";

				case SampleSaveDecision.Save:
					if (await WriteAsync(pane) is { } failure)
						return failure;

					break;

				default:
					await _documents.RevertAsync(pane.FilePath);
					break;
			}
		}

		RemovePane(pane);

		return null;
	}

	private async Task<ClosedFile> CloseTabAsync(DocumentArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);
		var closed = new ClosedFile(pane.FilePath, pane.Title);

		// A tab that stays open ends the run as unavailable, so a caller with no window does not read a completed run.
		if (await CloseCoreAsync(pane) is { } reason)
			throw new CommandUnavailableException(reason);

		return closed;
	}

	/// <summary>Asks once what to do with the unsaved changes of every document when the window closes.</summary>
	/// <returns>
	/// <see langword="true"/> when the window may close; otherwise, <see langword="false"/> because the answer or a failed save kept it open.
	/// </returns>
	/// <remarks>
	/// A document with several views counts once. Saving writes each document through the path of a closing tab, and the first save that fails keeps
	/// the window open, so no text is lost.
	/// </remarks>
	internal async Task<bool> ConfirmCloseAsync()
	{
		List<SamplePane> dirty = [.. _panes.Where(pane => pane.View.IsDirty).DistinctBy(pane => pane.FilePath, SampleDocuments.PathComparer)];

		if (dirty.Count == 0)
			return true;

		switch (dirty.Count == 1 ? await DecideSaveAsync(dirty[0]) : await DecideSaveAllAsync(dirty))
		{
			case SampleSaveDecision.Cancel:
				return false;

			case SampleSaveDecision.Save:
				foreach (SamplePane pane in dirty)
				{
					if (!await SaveAsync(pane))
						return false;
				}

				return true;

			default:
				return true;
		}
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

		foreach (SamplePane pane in _panes)
			pane.Session.ApplyTheme(Theme);

		foreach (MarkdownPreviewView preview in _previews)
			preview.ApplyTheme(Theme);

		ThemeChanged?.Invoke(this, EventArgs.Empty);
		Report($"Theme: {Theme.Name}");
	}

	/// <summary>Switches to the other theme of the catalog.</summary>
	internal void ToggleTheme()
	{
		SampleTheme next = SampleThemes.Catalog.Themes.First(theme => theme.Name != Theme.Name);
		SetTheme(next.Name);
	}

	// An editor allows its text only on the UI thread, which the project check's hook runs on, so the check reads the text of each open
	// editor of a covered file from here and the files on disk by itself.
	private Dictionary<string, string> CaptureEditorTexts()
	{
		var texts = new Dictionary<string, string>(SampleDocuments.PathComparer);

		foreach (SamplePane pane in _panes.Where(pane => SampleProjectDiagnostics.Covers(pane.FilePath)))
			texts.TryAdd(pane.FilePath, pane.Editor.Text);

		return texts;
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

	private SamplePane? FindPane(string documentId) => _panes.FirstOrDefault(pane => SampleDocuments.PathComparer.Equals(pane.FilePath, documentId));

	private IEnumerable<SamplePane> PanesOf(string path) => _panes.Where(pane => SampleDocuments.PathComparer.Equals(pane.FilePath, path));

	// A tab shows its editor text, which can be ahead of the file; a file without a tab is read from disk.
	private string? ReadText(string path)
	{
		if (FindPane(path) is { } pane)
			return pane.Editor.Text;

		try
		{
			return File.Exists(path) ? File.ReadAllText(path) : null;
		}
		catch (IOException)
		{
			return null;
		}
	}

	private SamplePane CreatePane(string path, string text, int instance)
	{
		var editor = new TextEditor
		{
			FontFamily = new("Consolas, Menlo, monospace"),
			ShowLineNumbers = true,
			Text = text,
		};

		editor.FontSize = _settings.FontSize;

		var session = new SampleEditorSession(
			editor,
			documentId: path,
			Theme,
			features: FeaturesFor(path),
			hoverDelay: _settings.HoverDelay,
			ApplyEditAsync,
			navigateToDocumentAsync: NavigateToDefinitionAsync,
			logger: _logger
		);

		session.LineStatus.Bind(path, editor.Text);

		// The text shows how it indents, and the tab size of the settings serves where it shows nothing.
		session.Editing.DetectIndentation(_settings.TabSize);

		var view = new EditorDocumentView($"{path} #{++_viewCount}", editor, s_publishDelay);
		var pane = new SamplePane(editor, session, view, instance);

		// The coordinator moves the view while a rename runs, so the pane follows once the rename is done.
		view.DocumentRenamed += (_, _) => _dispatcher.Post(() => FollowRename(pane));
		view.ConflictChanged += (_, _) => _dispatcher.Post(() => KeepTypedText(pane));
		Panels.Watch(pane);

		// An edit of a covered file changes what the project check finds, so the check runs again once the typing settles.
		editor.TextChanged += (_, _) =>
		{
			if (SampleProjectDiagnostics.Covers(pane.FilePath))
				_projectDiagnostics.HandleProjectChanged();
		};

		return pane;
	}

	// Two views of one document changed the same lines before either published; as a reload conflict keeps the editor text, the view whose
	// publication came second keeps its side of those lines, every other change of both views stays, and the status line says so.
	private void KeepTypedText(SamplePane pane)
	{
		if (_isDisposed || !pane.View.HasConflict)
			return;

		pane.View.KeepViewText();
		Report($"{Path.GetFileName(pane.FilePath)}: two views changed the same lines, and the later change replaced the side of the other view");
	}

	// The coordinator moved the view with the document, so the pane keeps its editor and view and rebuilds only the language session, whose
	// controllers serve one document id.
	private void FollowRename(SamplePane pane)
	{
		if (
			_isDisposed
			|| !_panes.Contains(pane)
			|| pane.View.DocumentId is not { } newPath
			|| SampleDocuments.PathComparer.Equals(newPath, pane.FilePath)
		)
		{
			return;
		}

		pane.Session.FollowRename(newPath, FeaturesFor(newPath));
		_projectDiagnostics.HandleProjectChanged();
		TabsChanged?.Invoke(this, EventArgs.Empty);
	}

	private void RemovePane(SamplePane pane)
	{
		int index = _panes.IndexOf(pane);

		if (index < 0)
			return;

		DisposePane(pane);
		_panes.RemoveAt(index);
		TabsChanged?.Invoke(this, EventArgs.Empty);

		if (pane == _activePane)
			ActivePane = _panes.Count == 0 ? null : _panes[Math.Min(index, _panes.Count - 1)];
	}

	private void DisposePane(SamplePane pane)
	{
		_documents.Detach(pane.View);

		pane.View.Dispose();
		pane.Session.Dispose();
	}
}
