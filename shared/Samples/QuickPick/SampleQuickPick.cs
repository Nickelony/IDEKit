using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor.Media;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Controllers.WorkspaceSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;
using Nickelony.Toolkit.QuickPick.Commands;
using Nickelony.Toolkit.QuickPick.Files;
using Nickelony.Toolkit.Settings.QuickPick;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Navigation;
using Nickelony.Toolkit.QuickPick.Avalonia;
using IconImage = Avalonia.Media.IImage;
using PlacementTarget = Avalonia.Controls.Control;
#else
using System.Windows;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Navigation;
using Nickelony.Toolkit.QuickPick.Wpf;
using IconImage = System.Windows.Media.ImageSource;
using PlacementTarget = System.Windows.UIElement;
#endif // AVALONIAEDIT

namespace Nickelony.Samples;

/// <summary>
/// Drives the quick pick of the sample: the files, the commands, the open editors, the go to line and the symbol modes, in a window near the top
/// of the main window.
/// </summary>
/// <remarks>
/// <para>
/// The files mode has no prefix, so it opens with Ctrl+P; the other modes are picked by typing their prefix,
/// and <c>?</c> lists them. The icon of a command is a dot in the color of its category, and an unsaved document shows an orange dot,
/// which shows how the window asks the host for the image of an icon key. A file name followed by a colon and a line, as in <c>sample.lua:12</c>,
/// opens the file at that line.
/// </para>
/// <para>
/// Ctrl+Shift+O opens the symbols of the active document (<c>@</c>, and <c>@:</c> grouped by kind), and Ctrl+T searches the symbols
/// of the workspace (<c>#</c>) in the language servers that run. The icon of a symbol is a dot in the color of the group its kind belongs to.
/// </para>
/// </remarks>
internal sealed partial class SampleQuickPick : IDisposable
{
	private static readonly ArgbColor[] s_categoryColors =
	[
		ArgbColor.FromRgb(0x2E, 0x86, 0xDE),
		ArgbColor.FromRgb(0x27, 0xAE, 0x60),
		ArgbColor.FromRgb(0xE6, 0x7E, 0x22),
		ArgbColor.FromRgb(0x8E, 0x44, 0xAD),
		ArgbColor.FromRgb(0xC0, 0x39, 0x2B),
		ArgbColor.FromRgb(0x16, 0xA0, 0x85),
	];

	private static readonly Dictionary<string, ArgbColor> s_symbolColors = CreateSymbolColors();

	private const int MaxClosedCount = 50;

	private readonly Dictionary<string, IconImage> _icons = [];

	// The files whose tab was closed, from the oldest to the newest, and the files the tabs showed when they last changed: the host remembers what
	// the file list cannot see. The file list reads the history on the UI thread, where the tabs change.
	private readonly List<string> _closed = [];

	private string[] _shown = [];

	private readonly SampleTabs _tabs;
	private readonly FileQuickPickProvider _files;
	private readonly CommandQuickPickProvider _commands;
	private readonly ColorPresentationQuickPickProvider _colors = new();

	private QuickPickPresenter? _presenter;

	/// <param name="files">The files of the sample, whose folder the file mode lists and whose recents file the palette keeps.</param>
	/// <param name="tabs">The tabs that the modes list and activate.</param>
	/// <param name="servers">The language servers that the workspace symbol mode searches.</param>
	/// <param name="runner">The runner that the command mode lists and runs the picked command through.</param>
	/// <param name="keyBindings">The key bindings whose shortcuts the command mode shows.</param>
	/// <param name="openFileAsync">Shows a file in a tab and reports a failure in the status line.</param>
	/// <param name="logger">Receives the contained failures of the controller and of the file list, and the diagnostics of its file watchers.</param>
	/// <remarks>
	/// The controller belongs to the creating thread, which is the UI thread, and takes the synchronization context that the thread has.
	/// </remarks>
	internal SampleQuickPick(
		SampleFiles files,
		SampleTabs tabs,
		SampleServerSet servers,
		CommandRunner runner,
		SampleKeyBindings keyBindings,
		Func<string, Task> openFileAsync,
		ILogger logger
	)
	{
		string root = LocalPath.Normalize(files.Root);

		_tabs = tabs;
		_tabs.TabsChanged += HandleTabsChanged;

		// The list leaves out what the .gitignore files of the folder name, offers the files whose tab was closed as recently opened, and logs what
		// its file watchers report.
		_files = new FileQuickPickProvider(
			rootPaths: [root],
			pathComparison: SampleDocuments.PathComparison,
			openFileAsync: (request, _) => OpenFileAsync(openFileAsync, tabs, request),
			listOpenTabs: () => ListOpenEditors(tabs),

			options: new FileQuickPickOptions
			{
				ExcludeGlobs = ["bin", "obj", ".git", SampleFiles.StateFolderName],
				HonorGitIgnore = true,
				GetHistoryPaths = GetClosedPaths,
				Logger = logger,
			},

			reportFault: exception => LogContainedFailure(logger, exception)
		);

		// The palette lists the catalog of the runner that the keys and the menus use, dims a command whose descriptor names a reason, and runs the
		// accepted command through the same runner. It closes when it accepts, so SampleCommands reports a command that fails or cannot run through the
		// Ran event of the runner.
		_commands = new CommandQuickPickProvider(
			runner,
			new CommandQuickPickHooks { GetShortcutText = descriptor => keyBindings.GetDisplayText(descriptor.Id) }
		);

		// Every provider answers to its own prefix, so the sample offers each one without an override.
		Controller = new QuickPickController(
			modes:
			[
				new QuickPickMode(_files),
				new QuickPickMode(_commands),
				new QuickPickMode(_colors),

				new QuickPickMode(
					new OpenEditorsQuickPickProvider(
						() => ListOpenEditors(tabs),
						editor => ActivateEditor(tabs, editor),
						new OpenEditorsQuickPickOptions { RootPaths = [root] }
					)
				),

				new QuickPickMode(
					new GoToLineQuickPickProvider(() => tabs.ActivePane is { } pane ? new TextEditorNavigationTarget(pane.Editor) : null)
				),

				new QuickPickMode(
					new DocumentSymbolQuickPickProvider(
						() => DescribeActiveDocument(tabs),
						reportFault: exception => LogContainedFailure(logger, exception)
					)
				),

				new QuickPickMode(
					new DocumentSymbolQuickPickProvider(
						() => DescribeActiveDocument(tabs),

						DocumentSymbolQuickPickOptions.Default with
						{
							GroupByKind = true,
						},

						exception => LogContainedFailure(logger, exception)
					)
				),

				new QuickPickMode(
					new WorkspaceSymbolQuickPickProvider(
						getProviders: () => servers.WorkspaceSymbolProviders,
						openAsync: (symbol, _) => OpenSymbolAsync(openFileAsync, tabs, symbol),
						options: new WorkspaceSymbolQuickPickOptions { RootPaths = [root] },
						reportFault: exception => LogContainedFailure(logger, exception)
					)
				),
			],

			recentStore: JsonQuickPickRecentStore.Create(files.QuickPickRecentsPath),
			options: QuickPickControllerOptions.Default,
			reportFault: exception => LogContainedFailure(logger, exception)
		);

		// The list follows the folder on a background thread, and the controller moves the request for a new list to the UI thread.
		_files.FilesChanged += (_, _) => Controller.RequestRefresh();
	}

	/// <summary>The controller of the palette, which a window shows through <see cref="Attach"/>.</summary>
	internal QuickPickController Controller { get; }

	/// <summary>Whether the palette window is open, which a test reads.</summary>
	internal bool IsWindowOpen => _presenter?.IsOpen == true;

	/// <summary>Opens the quick pick in the files mode, which has no prefix.</summary>
	internal void OpenFiles() => Controller.Open();

	/// <summary>Opens the quick pick in the command mode.</summary>
	internal void OpenCommands() => Controller.Open(_commands.Prefix);

	/// <summary>Opens the quick pick in the mode that lists the ways to write a color.</summary>
	/// <param name="presentations">The presentations of one color, in the order the provider prefers.</param>
	/// <param name="apply">Writes the accepted presentation; it answers whether the document took the edits.</param>
	internal void OpenColorPresentations(IReadOnlyList<ColorPresentation> presentations, Func<ColorPresentation, bool> apply)
	{
		_colors.Offer(presentations, apply);
		Controller.Open(_colors.Prefix);
	}

	/// <summary>Opens the quick pick in the go to line mode.</summary>
	internal void OpenGoToLine() => Controller.Open(":");

	/// <summary>Opens the quick pick in the mode that lists the symbols of the active document.</summary>
	internal void OpenSymbols() => Controller.Open("@");

	/// <summary>Opens the quick pick in the mode that searches the symbols of the workspace.</summary>
	internal void OpenWorkspaceSymbols() => Controller.Open("#");

	/// <summary>Shows the palette in a window placed against an element of the main window.</summary>
	/// <param name="host">The element the palette hangs from.</param>
	/// <param name="theme">The look of the window.</param>
	internal void Attach(PlacementTarget host, SampleTheme theme)
	{
		_presenter?.Dispose();
		_presenter = new QuickPickPresenter(host, Controller, theme: ThemeOf(theme), hooks: new QuickPickPresenterHooks { ResolveIcon = IconOf });
	}

	/// <summary>Switches the look of the palette window.</summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		if (_presenter is not null)
			_presenter.Theme = ThemeOf(theme);
	}

	public void Dispose()
	{
		_tabs.TabsChanged -= HandleTabsChanged;

		// The file list stops first, so its background thread raises no more refreshes of a controller that is going away.
		_files.Dispose();
		_presenter?.Dispose();
		Controller.Dispose();
	}

	private void HandleTabsChanged(object? sender, EventArgs e)
	{
		string[] shown = [.. _tabs.Panes.Select(pane => pane.FilePath)];

		foreach (string path in _shown.Except(shown, SampleDocuments.PathComparer))
		{
			_closed.RemoveAll(known => SampleDocuments.PathComparer.Equals(known, path));
			_closed.Add(path);

			if (_closed.Count > MaxClosedCount)
				_closed.RemoveAt(0);
		}

		_shown = shown;
	}

	private string[] GetClosedPaths() => [.. _closed];

	// The file opens in a tab like one chosen in the explorer, and a line and column typed after its name place the caret, clamped to the file.
	// A negative line counts from the end of the file. Ctrl+Enter opens the file in the second editor group, in the view that a split of the
	// document made earlier or else in a new one.
	private static async Task OpenFileAsync(Func<string, Task> openFileAsync, SampleTabs tabs, FileOpenRequest request)
	{
		await openFileAsync(request.FilePath);

		SamplePane? opened = tabs.Panes.Showing(request.FilePath).FirstOrDefault();

		if (opened is not null && request.OpensToSide)
		{
			opened = tabs.Panes.Showing(request.FilePath).FirstOrDefault(pane => pane.Instance > 1) ?? await tabs.SplitAsync(opened);

			if (opened is not null)
				tabs.ActivePane = opened;
		}

		if (opened is not null && request.Line is { } line)
		{
			tabs.ActivePane = opened;

			var target = new TextEditorNavigationTarget(opened.Editor);
			target.MoveCaret(LineColumnQuery.ResolveLine(line, target.LineCount), request.Column ?? 1);
		}
	}

	// A tab whose language answers no outline, such as a settings file, has no symbols to list.
	private static SymbolDocumentDescriptor? DescribeActiveDocument(SampleTabs tabs)
	{
		return tabs.ActivePane is { Session.Features.DocumentSymbols: { } provider } pane
			? new SymbolDocumentDescriptor(
				provider,
				documentUri: SampleDocuments.UriOf(pane.FilePath),
				documentText: pane.Editor.Text,
				target: new TextEditorNavigationTarget(pane.Editor)
			)
			: null;
	}

	// The symbol opens in a tab like a file chosen in the explorer, with the caret at the start of its name as VS Code places it.
	internal static async Task OpenSymbolAsync(Func<string, Task> openFileAsync, SampleTabs tabs, WorkspaceSymbol symbol)
	{
		if (symbol.Location.DocumentUri.LocalPath is not { } path)
			return;

		await openFileAsync(path);

		if (
			symbol.Location.Range is { } range
			&& tabs.Panes.FirstOrDefault(pane => SampleDocuments.PathComparer.Equals(pane.FilePath, path)) is { } opened
		)
		{
			tabs.ActivePane = opened;
			new TextEditorNavigationTarget(opened.Editor).MoveCaret(range.Start.Line + 1, range.Start.Character + 1);
		}
	}

	private static IReadOnlyList<OpenTabDescriptor> ListOpenEditors(SampleTabs tabs) =>
		[.. tabs.Panes.Select(pane => new OpenTabDescriptor(pane.Title, SampleDocuments.UriOf(pane.FilePath), pane.View.IsDirty) { Tag = pane })];

	private static void ActivateEditor(SampleTabs tabs, OpenTabDescriptor editor)
	{
		if (editor.Tag is SamplePane pane && tabs.Panes.Contains(pane))
			tabs.ActivePane = pane;
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "The quick pick contained a failure.")]
	private static partial void LogContainedFailure(ILogger logger, Exception exception);

	private static QuickPickTheme ThemeOf(SampleTheme theme)
	{
		return new()
		{
			Background = theme.Surface.ToBrush(),
			Foreground = theme.Foreground.ToBrush(),
			BorderBrush = theme.Border.ToBrush(),
			ActiveBackground = theme.Selection.ToBrush(),
			ActiveForeground = theme.Foreground.ToBrush(),
		};
	}

	// The kinds of one group share a color, so the symbols of a type, of a callable, of a value and of a container read apart at a glance.
	private static Dictionary<string, ArgbColor> CreateSymbolColors()
	{
		var colors = new Dictionary<string, ArgbColor>();

		foreach (DocumentSymbolKind kind in Enum.GetValues<DocumentSymbolKind>())
		{
			colors[kind.ToIconKey()] = kind switch
			{
				DocumentSymbolKind.Class
				or DocumentSymbolKind.Struct
				or DocumentSymbolKind.Interface
				or DocumentSymbolKind.Enum
				or DocumentSymbolKind.TypeParameter => ArgbColor.FromRgb(0xE6, 0x7E, 0x22),

				DocumentSymbolKind.Method
				or DocumentSymbolKind.Function
				or DocumentSymbolKind.Constructor
				or DocumentSymbolKind.Event
				or DocumentSymbolKind.Operator => ArgbColor.FromRgb(0x8E, 0x44, 0xAD),

				DocumentSymbolKind.Field
				or DocumentSymbolKind.Property
				or DocumentSymbolKind.Variable
				or DocumentSymbolKind.Constant
				or DocumentSymbolKind.EnumMember => ArgbColor.FromRgb(0x2E, 0x86, 0xDE),

				DocumentSymbolKind.File or DocumentSymbolKind.Module or DocumentSymbolKind.Namespace or DocumentSymbolKind.Package =>
					ArgbColor.FromRgb(0x27, 0xAE, 0x60),

				_ => ArgbColor.FromRgb(0x16, 0xA0, 0x85),
			};
		}

		return colors;
	}

	// A category keeps one color for the session, so the dots of one menu match, and the dot of an unsaved document is the same orange everywhere.
	private IconImage IconOf(string category)
	{
		if (!_icons.TryGetValue(category, out IconImage? icon))
		{
			ArgbColor color =
				category == OpenTabDescriptor.UnsavedIconKey ? ArgbColor.FromRgb(0xE6, 0x7E, 0x22)
				: s_symbolColors.TryGetValue(category, out ArgbColor symbolColor) ? symbolColor
				: s_categoryColors[category.Sum(character => character) % s_categoryColors.Length];

#if AVALONIAEDIT
			icon = new DrawingImage(
				new GeometryDrawing { Brush = color.ToBrush(), Geometry = new EllipseGeometry(new Rect(x: 2.0, y: 2.0, width: 12.0, height: 12.0)) }
			);
#else
			var dot = new DrawingImage(new GeometryDrawing(color.ToBrush(), null, new EllipseGeometry(new Point(8.0, 8.0), 6.0, 6.0)));

			dot.Freeze();
			icon = dot;
#endif

			_icons[category] = icon;
		}

		return icon;
	}
}
