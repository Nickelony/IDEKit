using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Controllers.WorkspaceSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;
using Nickelony.Toolkit.QuickPick.Commands;
using Nickelony.Toolkit.QuickPick.Files;
using Nickelony.Toolkit.Settings.QuickPick;
#if AVALONIA
using Avalonia;
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.QuickPick.Avalonia;
using IconImage = Avalonia.Media.IImage;
using PlacementTarget = Avalonia.Controls.Control;
#else
using System.Windows;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.QuickPick.Wpf;
using IconImage = System.Windows.Media.ImageSource;
using PlacementTarget = System.Windows.UIElement;
#endif // AVALONIA

namespace Nickelony.Samples;

/// <summary>
/// Drives the quick pick of the sample, a popup with its files, commands, open editors, go to line and symbol modes, near the
/// top of the main window.
/// </summary>
/// <remarks>
/// <para>
/// The files mode has no prefix, so it opens with Ctrl+P; the other modes are picked by typing their prefix,
/// and <c>?</c> lists them. A command's icon is a dot in the color of its category, and an unsaved document shows
/// an orange dot, which shows how the popup asks the host for an image. A file name followed by a colon
/// and a line, as in <c>sample.lua:12</c>, opens the file at that line.
/// </para>
/// <para>
/// Ctrl+Shift+O opens the symbols of the active document (<c>@</c>, and <c>@:</c> grouped by kind), and Ctrl+T searches
/// workspace symbols (<c>#</c>) in running language servers. A symbol's icon is a dot in the color
/// of the group of its kind.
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

	/// <param name="files">
	/// The files of the sample, whose folder the file mode lists and whose recents file the palette keeps.
	/// </param>
	/// <param name="tabs">The tabs that the modes list and activate.</param>
	/// <param name="servers">The language servers that the workspace symbol mode searches.</param>
	/// <param name="runner">The runner that the command mode lists and runs the picked command through.</param>
	/// <param name="keyBindings">The key bindings whose shortcuts the command mode shows.</param>
	/// <param name="openFileAsync">Shows a file in a tab and reports a failure in the status line.</param>
	/// <param name="logger">
	/// Receives the contained failures of the controller and of the file list, and the diagnostics
	/// of its file watchers.
	/// </param>
	/// <remarks>
	/// The controller belongs to the creating thread, which is the UI thread, and takes the synchronization context
	/// that the thread has.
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
		string root = LocalPath.Normalize(files.RootFolderPath);

		_tabs = tabs;
		_tabs.TabsChanged += HandleTabsChanged;

		// The list leaves out what the .gitignore files of the folder name and what the explorer hides or dims, offers the files whose tab was closed as recently opened, and logs what
		// its file watchers report.
		_files = new FileQuickPickProvider(
			rootFolderPaths: [root],
			pathComparison: SampleDocuments.PathComparison,
			openFileAsync: (request, _) => OpenFileAsync(openFileAsync, tabs, request),
			listOpenTabs: () => ListOpenEditors(tabs),

			options: new FileQuickPickOptions
			{
				ExcludeGlobs = ["bin", "obj", ".git", SampleFiles.StateFolderName],
				HonorGitIgnore = true,
				EntryFilter = files.Visibility.Filter,
				GetRecentlyOpenedPaths = GetClosedPaths,
			},

			logger,
			reportFault: exception => LogContainedFailure(logger, exception)
		);

		// The palette lists the catalog of the runner that the keys and the menus use, dims a command whose descriptor names a reason, and runs the
		// accepted command through the same runner. It closes when it accepts, so SampleCommands reports a command that fails or cannot run through the
		// CommandRunCompleted event of the runner.
		_commands = new CommandQuickPickProvider(
			runner,
			new CommandQuickPickHooks { GetShortcutText = descriptor => keyBindings.GetShortcutText(descriptor.Id) }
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
						listOpenTabs: () => ListOpenEditors(tabs),
						activate: editor => ActivateEditor(tabs, editor),
						identityPolicy: SampleDocuments.IdentityPolicy,
						options: new OpenEditorsQuickPickOptions { RootFolderPaths = [root] }
					)
				),

				new QuickPickMode(new GoToLineQuickPickProvider(() => tabs.ActivePane is { } pane ? pane.CodeEditor : null)),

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
						openSymbolAsync: (symbol, _) => OpenSymbolAsync(openFileAsync, tabs, symbol),
						identityPolicy: SampleDocuments.IdentityPolicy,
						options: new WorkspaceSymbolQuickPickOptions { RootFolderPaths = [root] },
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

	/// <summary>The controller of the palette, which a popup shows through <see cref="Attach"/>.</summary>
	internal QuickPickController Controller { get; }

	/// <summary>Whether the palette popup is open, which a test reads.</summary>
	internal bool IsPopupOpen => _presenter?.IsOpen == true;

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

	/// <summary>Shows the palette in a popup placed against an element of the main window.</summary>
	/// <param name="placementTarget">The element the palette hangs from.</param>
	/// <remarks>
	/// The popup holds a lookless box, so the Light, Dark or high-contrast variant of the application restyles it.
	/// </remarks>
	internal void Attach(PlacementTarget placementTarget)
	{
		_presenter?.Dispose();
		_presenter = new QuickPickPresenter(placementTarget, Controller, new QuickPickPresenterHooks { ResolveIcon = IconOf });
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
	// A negative line counts from the end of the file.

	// Ctrl+Enter opens the file in the group beside the active one, in the view that group shows or in a new one, and in a new group to the
	// right when no group stands beside.
	private static async Task OpenFileAsync(Func<string, Task> openFileAsync, SampleTabs tabs, FileOpenRequest request)
	{
		await openFileAsync(request.FilePath);

		// The open made the tab of the file the active one, so the side is the side of that tab.
		SamplePane? opened =
			tabs.ActivePane is { } active && SampleDocuments.PathComparer.Equals(active.FilePath, request.FilePath)
				? active
				: tabs.Panes.Showing(request.FilePath).FirstOrDefault();

		if (opened is not null && request.OpenToSide)
		{
			opened = await tabs.ShowToTheSideAsync(opened);

			if (opened is not null)
				tabs.ActivePane = opened;
		}

		if (opened is not null && request.LineNumber is { } lineNumber)
		{
			tabs.ActivePane = opened;

			var target = opened.CodeEditor;
			target.MoveCaret(LineColumnQuery.ResolveLine(lineNumber, target.LineCount), request.ColumnNumber ?? 1);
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
				target: pane.CodeEditor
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
			opened.CodeEditor.MoveCaret(range.Start.Line + 1, range.Start.Character + 1);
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

	// The kinds of one group share a color, so the symbols of a type, of a callable, of a value and of a container read apart at a glance.
	// A custom kind has the icon key of Generic, so it takes the color of the remaining kinds.
	private static Dictionary<string, ArgbColor> CreateSymbolColors()
	{
		var colors = new Dictionary<string, ArgbColor>();

		AddSymbolColor(
			colors,
			ArgbColor.FromRgb(0xE6, 0x7E, 0x22),
			DocumentSymbolKind.Class,
			DocumentSymbolKind.Struct,
			DocumentSymbolKind.Interface,
			DocumentSymbolKind.Enum,
			DocumentSymbolKind.TypeParameter
		);

		AddSymbolColor(
			colors,
			ArgbColor.FromRgb(0x8E, 0x44, 0xAD),
			DocumentSymbolKind.Method,
			DocumentSymbolKind.Function,
			DocumentSymbolKind.Constructor,
			DocumentSymbolKind.Event,
			DocumentSymbolKind.Operator
		);

		AddSymbolColor(
			colors,
			ArgbColor.FromRgb(0x2E, 0x86, 0xDE),
			DocumentSymbolKind.Field,
			DocumentSymbolKind.Property,
			DocumentSymbolKind.Variable,
			DocumentSymbolKind.Constant,
			DocumentSymbolKind.EnumMember
		);

		AddSymbolColor(
			colors,
			ArgbColor.FromRgb(0x27, 0xAE, 0x60),
			DocumentSymbolKind.File,
			DocumentSymbolKind.Module,
			DocumentSymbolKind.Namespace,
			DocumentSymbolKind.Package,
			DocumentSymbolKind.Section
		);

		AddSymbolColor(
			colors,
			ArgbColor.FromRgb(0x16, 0xA0, 0x85),
			DocumentSymbolKind.String,
			DocumentSymbolKind.Number,
			DocumentSymbolKind.Boolean,
			DocumentSymbolKind.Array,
			DocumentSymbolKind.Object,
			DocumentSymbolKind.Key,
			DocumentSymbolKind.Null,
			DocumentSymbolKind.Generic
		);

		return colors;
	}

	private static void AddSymbolColor(Dictionary<string, ArgbColor> colors, ArgbColor color, params DocumentSymbolKind[] kinds)
	{
		foreach (DocumentSymbolKind kind in kinds)
			colors[kind.ToIconKey()] = color;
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

#if AVALONIA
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
