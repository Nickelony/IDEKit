namespace Nickelony.Repository.Tests;

public sealed partial class PublicSurfaceGuardTests
{
	// A public type that no library or sample of the repository names in code, keyed "{project below Nickelony}: {type}".
	// Each reason opens with one of the keys in s_reasonKeys.
	private static readonly AllowList s_unconsumedTypes = new(
		"unconsumed public types",

		(
			"Toolkit.TreeList: ITreeListDecorationSource",
			"scenario: A host with a version control status or the problems of a file decorates the rows of a file tree by path, with a color kind, a badge and a tooltip that repaint with no reload (TreeListGuide)."
		),

		(
			"Lsp.Client: TcpLanguageServerTransport",
			"scenario: A host reaches a server that listens on a port, or starts one on a port, through this transport instead of stdio (ClientGuide)."
		),

		(
			"Lsp.Client: TcpLanguageServerTransportOptions",
			"scenario: A host sets the address of a TCP server, or the time a server it started may take to listen (ClientGuide)."
		),

		(
			"Lsp.Provider: CompositeLanguageServerFeatureProvider",
			"scenario: A host serves one document from several language servers, such as a language service next to a linter, as the one provider that its controllers take (ProviderGuide)."
		),

		(
			"Lsp.Provider: CompositeLanguageServerFeatureProviderOptions",
			"scenario: A host that serves a workspace of several languages tells the composite which server takes which document (ProviderGuide)."
		),

		(
			"CodeKit.Editor.Wpf: FindMatchRenderer",
			"scenario: A host that finds in an editor of its own, with a controller it drives itself, adds the renderer to the text view and gets the fills of the matches from the keys (EditorGuide)."
		),

		(
			"CodeKit.Editor.Avalonia: FindMatchRenderer",
			"scenario: A host that finds in an editor of its own, with a controller it drives itself, adds the renderer to the text view and gets the fills of the matches from the keys (EditorGuide)."
		),

		(
			"CodeKit.Editor.Wpf: EditorGutterOptions",
			"scenario: A host sets the space around the line numbers and before the text, or keeps the dotted line of the engine, where the sample takes the defaults (EditorUsageGuide)."
		),

		(
			"CodeKit.Editor.Avalonia: EditorGutterOptions",
			"scenario: A host sets the space around the line numbers and before the text, or keeps the dotted line of the engine, where the sample takes the defaults (EditorUsageGuide)."
		),

		(
			"CodeKit.Editor.Wpf: FoldingChevronMode",
			"scenario: A host that wants the chevrons of expanded folds on at all times or never sets ExpandedChevrons on the margin (EditorUsageGuide)."
		),

		(
			"CodeKit.Editor.Avalonia: FoldingChevronMode",
			"scenario: A host that wants the chevrons of expanded folds on at all times or never sets ExpandedChevrons on the margin (EditorUsageGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: FeaturePopupChrome",
			"scenario: A host that builds a popup of its own shows its content in the frame of the hover and restyles the frame by key (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: FeaturePopupChrome",
			"scenario: A host that builds a popup of its own shows its content in the frame of the hover and restyles the frame by key (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.Editor: FindReplaceOperations",
			"adopter: tomb-gate4 FindReplaceService runs the find-and-replace primitives over the text of its scripting editors."
		),

		(
			"CodeKit.Editor: SearchQuery",
			"adopter: tomb-gate4 FindReplaceService describes its searches with a SearchQuery."
		),

		(
			"CodeKit.Editor: SavePassPlanner",
			"scenario: A host with no editor control, such as a tool that saves an edited buffer, plans the final newline, the trim and the line terminators over the text it writes (EditorGuide)."
		),

		(
			"CodeKit.Editor: SavePassRequest",
			"scenario: A host with no editor control passes the text, the options and the carets of the pass before a save to the planner (EditorGuide)."
		),

		(
			"Toolkit.KeyBindings.Wpf: MouseButtonEventArgsExtensions",
			"extension: A host that dispatches the mouse presses of its own converts each press to a gesture stroke with ToKeyStroke."
		),

		(
			"Toolkit.KeyBindings.Avalonia: PointerPressedEventArgsExtensions",
			"extension: A host that dispatches the pointer presses of its own converts each press to a gesture stroke with ToKeyStroke."
		),

		(
			"Toolkit.KeyBindings.Avalonia: KeyChordRecorderExtensions",
			"extension: An Avalonia shortcut editor calls Record on the key-down event of its capture box (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings.Wpf: KeyChordRecorderExtensions",
			"extension: A WPF shortcut editor calls Record on the key-down event of its capture box (KeyBindingsGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: SemanticTokensColorizer",
			"scenario: A WPF host rebuilds the styles of its semantic tokens after a theme change through the Colorizer of its controller (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: SemanticTokensColorizer",
			"scenario: An Avalonia host rebuilds the styles of its semantic tokens after a theme change through the Colorizer of its controller (EditorLanguageFeaturesGuide)."
		),

		(
			"Toolkit.SpacedPanels.Wpf: SpacedGrid",
			"scenario: A WPF form lays out its labels and fields in a grid whose rows and columns are separated by a gap, with the definitions written as a string (SpacedPanelsGuide)."
		),

		(
			"Toolkit.SpacedPanels.Wpf: SpacedStackPanel",
			"scenario: A WPF dialog stacks its buttons with a gap that a collapsed button does not leave behind (SpacedPanelsGuide)."
		),

		(
			"Toolkit.SpacedPanels.Wpf: SpacedDockPanel",
			"scenario: A WPF window docks a toolbar, a status bar and a tree around its content with a gap between them (SpacedPanelsGuide)."
		),

		(
			"Toolkit.SpacedPanels.Wpf: SpacedUniformGrid",
			"scenario: A WPF page shows equal cells of buttons or tiles with a gap between the rows and the columns (SpacedPanelsGuide)."
		),

		(
			"Toolkit.SpacedPanels.Wpf: SpacedWrapPanel",
			"scenario: A WPF page wraps a set of chips or buttons into lines with a gap between the items and between the lines (SpacedPanelsGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingValidationResult",
			"scenario: A shortcut editor names the command that owns a colliding chord before it asks to take the chord over (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingServiceExtensions",
			"extension: A shortcut editor calls AddBindingAsync and RemoveBindingAsync on the service to edit one binding at a time (KeyBindingsGuide)."
		),

		(
			"Toolkit.Commands.Mcp.Lua: LuaScriptToolFactory",
			"scenario: A host lets an agent batch many commands in one call by adding the script tool to the bridge (CommandsGuide)."
		),

		(
			"Toolkit.Commands.Mcp.Lua: LuaScriptToolOptions",
			"scenario: A host bounds the run time and the command count of the scripts an agent sends (CommandsGuide)."
		),

		(
			"Toolkit.Commands.Mcp: AgentConnectedEventArgs",
			"scenario: A host shows that an agent is attached to the bridge and reads the number of its session (CommandsGuide)."
		),

		(
			"Toolkit.Commands.Mcp: AgentDisconnectedEventArgs",
			"scenario: A host tells the user that an agent left the bridge and reads the number of its session (CommandsGuide)."
		),

		(
			"Toolkit.Commands.Mcp: AcceptLoopStoppedEventArgs",
			"scenario: A host that learns the accept loop stopped reads the failure and starts the bridge again (CommandsGuide)."
		),

		(
			"Toolkit.Commands.Mcp: CommandMcpShellKind",
			"scenario: A host whose users paste the setup text into a shell other than the one of the platform, such as PowerShell on Linux, names that shell for the quoting of the command lines (CommandsGuide)."
		),

		(
			"Toolkit.TreeList: TreeListChangeKind",
			"scenario: A host with its own source tells the controller to reload one item, the roots, or to give an item a new key after it changed (TreeListGuide)."
		),

		(
			"Toolkit.TreeList.Files: FileNameStyle",
			"scenario: A host that stores its files on one known system checks names by the rules of that system instead of the portable ones (TreeListGuide)."
		),

		(
			"Toolkit.TreeList.Files: FileOperationPlan",
			"scenario: A host previews what a creation, a rename or a delete would do, and shows the reason of a refusal before it runs anything (TreeListGuide)."
		),

		(
			"Toolkit.TreeList.Files: FileOperationPlanner",
			"scenario: A host asks the planner for the steps of an operation and reads them without running them (TreeListGuide)."
		),

		(
			"Toolkit.TreeList.Files: FolderFileTrash",
			"scenario: A host that keeps deleted items in a trash folder of its own gives the service a FolderFileTrash, so a delete undoes (TreeListGuide)."
		),

		(
			"Toolkit.TreeList.Files: FoldersChangedEventArgs",
			"scenario: A host with a second view of a folder reloads the folders that an operation of the explorer changed (TreeListGuide)."
		),

		(
			"Toolkit.NativeIcons: ExecutableIconReader",
			"scenario: A launcher tool shows the icon of a game executable by reading its images from the file (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: ExecutableIconWriter",
			"scenario: A project setup tool stamps the icon of a game onto the launcher executable it copies into a project (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IconFileCodec",
			"scenario: A host converts the images of an executable to an .ico file, or reads an .ico file to stamp onto one (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IconImage",
			"scenario: A host decodes the PNG or bitmap bytes of one image of an icon with the imaging library it already uses (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IconImageSet",
			"scenario: A host picks the image of an icon that fits a size, or lists every image of it (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IconTargetKind",
			"scenario: A build tool tells which kind of target a result describes when it writes several (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IconTargetOutcome",
			"scenario: A build tool tells a written icon from a bundle that needs its property list converted first (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IconTargetResult",
			"scenario: A build tool shows the files it wrote and the sizes it could not produce (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: ApplicationIconWriter",
			"scenario: A release script on one machine writes the icon of an application for Windows, macOS and Linux from one 1024 pixel image (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: ApplicationIconRequest",
			"scenario: A release script names the executable, the bundle and the Linux prefix to write, and the sizes of each (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: ApplicationIconResult",
			"scenario: A release script lists, for each platform, what was written and which sizes the source lacked (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IconInstaller",
			"scenario: An installer or a settings page makes the new icons of an application show up for the current user (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IconInstallResult",
			"scenario: An installer shows the files it copied and the note about a missing icon cache tool (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IconInstallOutcome",
			"scenario: An installer tells a finished installation from a system that does not do it (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: FileIconService",
			"scenario: A project manager shows the icon that the operating system gives a launcher executable, a document or a folder (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: FileIconRequest",
			"scenario: A host asks for the icon of a file at a pixel size, or refuses an SVG answer because it draws raster images only (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: FileIconResult",
			"scenario: A host turns the PNG bytes or the ICO bytes of a file icon into its own image type (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: FileIconOutcome",
			"scenario: A host tells a path with no icon from an operating system that offers no lookup (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: FileIconSizeKind",
			"scenario: A host asks for the small, large, extra large or jumbo icon of a file, as the Windows shell names the sizes (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IconThemeOptions",
			"scenario: A packaging tool chooses the sizes, the theme and the context folder of the icons it installs, and adds an SVG (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IconThemeWriter",
			"scenario: A packaging tool on any machine lays out the hicolor icon files of a Linux application in the staging folder of an AppImage, a package or a Flatpak (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: AppBundleIconOptions",
			"scenario: A build tool names the icon file of a bundle and chooses the sizes of its .icns file (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: AppBundleIconWriter",
			"scenario: A packaging tool on any machine puts the icon into a macOS application bundle (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: ExecutableIconWriteOptions",
			"scenario: A build tool writes the icon of a launcher under the group id and image ids that its own tooling expects (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: RasterImage",
			"scenario: A host reads the pixels of an icon image for its own imaging library, or scales one large image to the sizes a platform wants (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: PngCodec",
			"scenario: A build tool reads or writes the PNG files of an icon without an imaging library (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IconResizeResult",
			"scenario: A build tool turns one large image into the sizes a platform wants and tells the user which sizes it could not produce (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IcnsCodec",
			"scenario: A build tool writes the .icns file of a macOS application, or reads one to convert its images (ShellIntegrationGuide)."
		),

		(
			"Toolkit.NativeIcons: IcnsDecodeResult",
			"scenario: A build tool lists the entries of an .icns file that it could not convert (ShellIntegrationGuide)."
		),

		(
			"Toolkit.FileAssociation: FileAssociationOutcome",
			"scenario: A settings page tells an applied association from one that macOS declares in the bundle at build time (ShellIntegrationGuide)."
		),

		(
			"Toolkit.FileAssociation: FileAssociationRequest",
			"scenario: A host describes the extension, the executable and the description of one association (ShellIntegrationGuide)."
		),

		(
			"Toolkit.FileAssociation: FileAssociationResult",
			"scenario: A host shows the reason when the operating system refused an association (ShellIntegrationGuide)."
		),

		(
			"Toolkit.FileAssociation: FileAssociationService",
			"scenario: A host associates the file types of its editor with the application for the current user at install time or from its settings (ShellIntegrationGuide)."
		),

		(
			"Toolkit.FileAssociation: InfoPlistDocumentTypeBuilder",
			"scenario: A macOS build renders the document types of the bundle from the same requests that set them on Windows (ShellIntegrationGuide)."
		),

		(
			"Toolkit.SingleInstance: SingleInstanceGate",
			"scenario: A desktop host takes the name at start-up and hands its command line to the first instance when it is a later one (SingleInstanceGuide)."
		),

		(
			"Toolkit.SingleInstance: SingleInstanceSendOutcome",
			"scenario: A later instance of a host decides whether to exit or to start from how the hand-over ended (SingleInstanceGuide)."
		),

		(
			"Toolkit.ColorSpaces: HslColor",
			"scenario: A host writes or reads a color as hue, saturation and lightness, as a style sheet does (ColorPickerDesign)."
		),

		(
			"Toolkit.ColorPicker.Wpf: ColorPickerLabels",
			"scenario: A WPF host translates the texts of the default template of a picker (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Avalonia: ColorPickerLabels",
			"scenario: An Avalonia host translates the texts of the default template of a picker (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Wpf: ColorSlider",
			"scenario: A WPF host places the slider of one channel in a layout of its own, or retemplates it (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Avalonia: ColorSlider",
			"scenario: An Avalonia host places the slider of one channel in a layout of its own, or retemplates it (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Wpf: ColorSquare",
			"scenario: A WPF host places the saturation and value square in a layout of its own, or retemplates it (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Avalonia: ColorSquare",
			"scenario: An Avalonia host places the saturation and value square in a layout of its own, or retemplates it (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Wpf: ColorSwatchActionKind",
			"scenario: A WPF host reads from the gesture of a grid what a person did on a swatch (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Avalonia: ColorSwatchActionKind",
			"scenario: An Avalonia host reads from the gesture of a grid what a person did on a swatch (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Wpf: ColorSwatchGrid",
			"scenario: A WPF host shows a palette as a grid of swatches outside a picker, or retemplates the grid (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Avalonia: ColorSwatchGrid",
			"scenario: An Avalonia host shows a palette as a grid of swatches outside a picker, or retemplates the grid (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Wpf: ColorSwatchModel",
			"scenario: A WPF host writes the template of a swatch from the model of a slot (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Avalonia: ColorSwatchModel",
			"scenario: An Avalonia host writes the template of a swatch from the model of a slot (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Wpf: SwatchInvokedEventArgs",
			"scenario: A WPF host reads the palette, the slot and the action of a gesture on a grid it hosts (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Avalonia: SwatchInvokedEventArgs",
			"scenario: An Avalonia host reads the palette, the slot and the action of a gesture on a grid it hosts (ColorPickerGuide)."
		),

		(
			"Toolkit.MessageBox.Wpf: MessageBoxOverlay",
			"scenario: A WPF host retemplates the frame and the caption of the overlay that shows a box inside its owner window (MessageBoxGuide)."
		),

		(
			"Toolkit.MessageBox.Avalonia: MessageBoxOverlay",
			"scenario: An Avalonia host retemplates the frame and the caption of the overlay that shows a box inside its owner window (MessageBoxGuide)."
		),

		(
			"Toolkit.QuickPick.Wpf: QuickPickBox",
			"scenario: A WPF host sets the size, the offset or the row template of the box that a presenter shows, and styles it by its keys (QuickPickGuide)."
		),

		(
			"Toolkit.QuickPick.Avalonia: QuickPickBox",
			"scenario: An Avalonia host sets the size, the offset or the row template of the box that a presenter shows, and styles it by its keys (QuickPickGuide)."
		),

		(
			"Toolkit.QuickPick.Wpf: QuickPickRowModel",
			"scenario: A WPF host writes the template of a row of the box from the model of a row (QuickPickGuide)."
		),

		(
			"Toolkit.QuickPick.Avalonia: QuickPickRowModel",
			"scenario: An Avalonia host writes the template of a row of the box from the model of a row (QuickPickGuide)."
		),

		(
			"Toolkit.TreeList.Wpf: TreeListRowElement",
			"scenario: A WPF host restyles the rows of the list with a style or a template of the row element, which the list creates (TreeListGuide)."
		),

		(
			"Toolkit.TreeList.Avalonia: TreeListRowElement",
			"scenario: An Avalonia host restyles the rows of the list with a style or a control theme of the row element, which the list creates (TreeListGuide)."
		),

		(
			"Toolkit.DragAndDrop.Wpf: DragPreview",
			"scenario: A WPF host restyles the preview that follows the pointer with a style or a template of the control, which the presenter creates (ThemingGuide)."
		),

		(
			"Toolkit.DragAndDrop.Avalonia: DragPreview",
			"scenario: An Avalonia host restyles the preview that follows the pointer with a style or a control theme of the control, which the presenter creates (ThemingGuide)."
		),

		(
			"Toolkit.Tasks: ProblemFileLocationMode",
			"scenario: A host tells a matcher whether its tool prints full paths, paths relative to a folder or either (TasksGuide)."
		),

		(
			"Toolkit.Tasks: ProblemMatchSession",
			"scenario: A host that runs a compiler in its own process feeds each line of its output to a session and reads the problems one line at a time (TasksGuide)."
		),

		(
			"Toolkit.Tasks: TaskVariableExpander",
			"scenario: A host expands the variables of a string of its own, such as a setting that names a command line, the way a task does (TasksGuide)."
		),

		(
			"Toolkit.Tasks: TaskVariableExpansion",
			"scenario: A host reads the expanded text of a string and the names of the variables that nothing defined (TasksGuide)."
		),

		(
			"Toolkit.Operations: OperationState",
			"scenario: A progress surface of a host tells a running operation from one that completed, failed or was canceled (OperationsGuide)."
		),

		(
			"Toolkit.Commands: StartedEventArgs",
			"scenario: A host handler of the Started event of the command runner reads the request and the operation id of a run that is about to start (CommandsGuide)."
		),

		(
			"Toolkit.Settings: ChangedEventArgs",
			"scenario: A host handler of the Changed event of a settings store reads the load that replaced the document from it (SettingsGuide)."
		),

		(
			"Toolkit.Settings: JsonDocumentStoreOptions",
			"scenario: A host that reloads from a file watcher passes the dispatcher of its UI so the Changed handler runs on the UI thread (SettingsGuide)."
		),

		(
			"Toolkit.SingleInstance: SingleInstanceCloser",
			"scenario: An updater asks every running executable of an install to save or ask its user and exit before it replaces the files they run from (SingleInstanceGuide)."
		),

		(
			"Toolkit.SingleInstance: SingleInstanceCloseRequest",
			"scenario: An updater names the executables of an install and how long a user may take to answer and an executable to exit (SingleInstanceGuide)."
		),

		(
			"Toolkit.SingleInstance: SingleInstanceCloseResult",
			"scenario: An updater reads whether it may proceed and which executables refused or are still open from the result of the request to close (SingleInstanceGuide)."
		),

		(
			"Toolkit.SingleInstance: SingleInstanceCloseAnswer",
			"scenario: An updater tells its user which executable refused to close and why, from its answer (SingleInstanceGuide)."
		),

		(
			"Toolkit.SingleInstance: SingleInstanceCloseOutcome",
			"scenario: An updater tells an executable that closed from one that refused, did not answer or could not be reached (SingleInstanceGuide)."
		),

		(
			"Toolkit.SingleInstance: SingleInstanceCloseDecision",
			"scenario: An editor with unsaved work refuses a request to close, and an editor that saved agrees and hands the gate the action that ends it (SingleInstanceGuide)."
		),

		(
			"Toolkit.AtomicFiles: AtomicFolderReplacer",
			"scenario: A host replaces a component folder, such as the engine files of a project, with a staged folder so that a failed update leaves the old folder working (AtomicFilesGuide)."
		),

		(
			"Toolkit.AtomicFiles: AtomicFolderReplaceRequest",
			"scenario: A host names the staged folder, the folder to replace and whether the old folder is kept (AtomicFilesGuide)."
		),

		(
			"Toolkit.AtomicFiles: AtomicFolderReplaceResult",
			"scenario: A host reads how a folder replacement ended and where the old content waits after a failed rollback (AtomicFilesGuide)."
		),

		(
			"Toolkit.AtomicFiles: AtomicFolderReplaceOutcome",
			"scenario: A host tells a replaced folder from one that was rolled back or could not be put back (AtomicFilesGuide)."
		),

		(
			"Toolkit.AsyncCoordination: KeyedSingleFlightGate",
			"scenario: Three views ask for the same download at once and the host wants it fetched once, with every view awaiting the one result (AsyncCoordinationGuide)."
		),

		(
			"Toolkit.AsyncCoordination: ErrorTracker",
			"scenario: A host lists the errors that escaped its handlers and tasks in a status bar, with the repeats of one error counted as one entry (AsyncCoordinationGuide)."
		),

		(
			"Toolkit.AsyncCoordination: ErrorEntry",
			"scenario: A host shows the type, the message, the details and the count of an error that its tracker lists (AsyncCoordinationGuide)."
		),

		(
			"Toolkit.AsyncCoordination: ErrorReportedEventArgs",
			"scenario: A host handler of the ErrorReported event of an error tracker reads the entry that was recorded (AsyncCoordinationGuide)."
		),

		(
			"Toolkit.AtomicFiles: FileHolderLocator",
			"scenario: A host whose move or delete of a file or a folder Windows refused names the programs that hold it, so the user knows which to close (AtomicFilesGuide)."
		),

		(
			"Toolkit.AtomicFiles: FileHolder",
			"scenario: A host lists the name and the identifier of each program that holds the file whose move or delete Windows refused (AtomicFilesGuide)."
		),

		(
			"Toolkit.Settings: JsonDocumentConflictPolicy",
			"scenario: Two processes of one application save the same settings file, and the host picks the policy that merges a save with the other's changes (SettingsGuide)."
		),

		(
			"Toolkit.Settings: JsonDocumentMismatchPolicy",
			"scenario: A host keeps the rest of a hand-edited settings file when one value has the wrong kind, and picks the policy that gives that property its default (SettingsGuide)."
		),

		(
			"Toolkit.Settings: JsonDocumentPropertyIssue",
			"scenario: A host lists the properties of a settings file that took their default, from the load result, so the user can fix them (SettingsGuide)."
		),

		(
			"Toolkit.Localization: FolderLocalizationFileSource",
			"scenario: A host reads its language folders with it (LocalizationGuide)."
		),

		(
			"Toolkit.Localization: ILocalizationFileSource",
			"scenario: A host that keeps its localization files in resources or in memory implements it (LocalizationGuide)."
		),

		(
			"Toolkit.Localization: KeyCheckReport",
			"scenario: A test of a host reads the unresolved keys from it (LocalizationGuide)."
		),

		(
			"Toolkit.Localization: LocalizationKeyCheck",
			"scenario: A test of a host checks the keys of its XAML files against the loaded language (LocalizationGuide)."
		),

		(
			"Toolkit.Localization: LocalizationProblem",
			"scenario: A host logs the defects that the localizer reports (LocalizationGuide)."
		),

		(
			"Toolkit.Localization: LocalizationProblemKind",
			"scenario: A host branches on the kind of a reported defect (LocalizationGuide)."
		),

		(
			"Toolkit.Localization: LocalizerOptions",
			"scenario: A host sets the preloaded files and the fallback language of its localizer (LocalizationGuide)."
		),

		(
			"Toolkit.Localization: PseudoLocalizer",
			"scenario: A host generates a pseudo-language to test its layout (LocalizationGuide)."
		),

		(
			"Toolkit.Localization: ProblemReportedEventArgs",
			"scenario: A host handler of the ProblemReported event reads the defect from it (LocalizationGuide)."
		),

		(
			"Toolkit.Localization: ScopedLocalizer",
			"scenario: A view model reads its strings through the scope of its type (LocalizationGuide)."
		),

		(
			"Toolkit.Localization.Wpf: LocalizeExtension",
			"scenario: A XAML file of a host writes the Localize markup extension (LocalizationGuide)."
		),

		(
			"Toolkit.Localization.Avalonia: LocalizeExtension",
			"scenario: A XAML file of a host writes the Localize markup extension (LocalizationGuide)."
		),

		(
			"Toolkit.FileWatching: FileSnapshotDiffer",
			"scenario: A host that substitutes IFileSnapshotTracker computes the reconciliation delta of its snapshots with it (FileWatchingGuide)."
		),

		(
			"Toolkit.FileWatching: FileSnapshotEntry",
			"scenario: The value of the snapshots that IFileSnapshotTracker exchanges, which a host that substitutes the tracker reads and writes (FileWatchingGuide)."
		),

		(
			"Toolkit.FuzzyMatching: ApproximateMatch",
			"adopter: tomb-gate4 SearchableComboBox, FormSearch, ContentBrowserViewModel, FormFunctionList and PopUpSearch read the distance of the best occurrence through Levenshtein.DistanceSubstring, which ApproximateMatcher replaces."
		),

		(
			"Toolkit.FuzzyMatching: ApproximateMatcher",
			"adopter: tomb-gate4 SearchableComboBox, FormSearch, ContentBrowserViewModel, FormFunctionList and PopUpSearch compare the distance of the best occurrence with their own threshold through Levenshtein.DistanceSubstring, which ApproximateMatcher replaces."
		),

		(
			"CodeKit.Editor: BookmarkSidecarStore",
			"adopter: tomb-gate4 TextEditorServiceComposition builds one with the extension of its bookmark sidecars."
		),

		(
			"CodeKit.Editor: EditorContextOptions",
			"scenario: A host that keeps a document private to the person inside its workspace folders, or bounds the selected text, sets it on the context service (EditorGuide)."
		),

		(
			"Toolkit.Commands: ICommandCatalog",
			"scenario: A host whose commands come from a store of its own, not from registrations, implements it (CommandsGuide)."
		),

		(
			"Toolkit.Commands: MutableCommandCatalog",
			"scenario: A host that loads scripts or plugins registers their commands while it runs and removes them again through the handle (CommandsGuide)."
		),

		(
			"Toolkit.QuickPick.Commands: CommandQuickPickOptions",
			"scenario: A host translates the texts of the palette, or lists the query commands, through it (QuickPickGuide)."
		),

		(
			"Lsp.Provider: LanguageServerClientCapabilitiesBuilder",
			"scenario: A host that adopts a client it built itself with LanguageServerFeatureProvider.Create builds the capability payload with it (ProviderAuthoring)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: GoToLineQuickPickOptions",
			"scenario: A host that localizes the texts of the go to line mode passes it to GoToLineQuickPickProvider (QuickPickGuide)."
		),

		(
			"CodeKit.Editor.Wpf: IAutoClosingService",
			"scenario: A host that composes services per editor substitutes its own implementation (EditorUsageGuide)."
		),

		(
			"CodeKit.Editor.Avalonia: IAutoClosingService",
			"scenario: A host that composes services per editor substitutes its own implementation (EditorUsageGuide)."
		),

		(
			"CodeKit.Editor: ILineCommentService",
			"scenario: A host that composes services per editor substitutes its own implementation (EditorUsageGuide)."
		),

		(
			"CodeKit.Editor: IDocumentFormatter",
			"scenario: A host formats the text of an editor with a formatter of its own through IDocumentFormatterService (EditorBindingGuide)."
		),

		(
			"CodeKit.Editor: BlockCommentRequest",
			"scenario: A host that toggles block comments over a text it holds with no editor builds the request for BlockCommentPlanner (EditorGuide)."
		),

		(
			"CodeKit.Editor: BlockCommentPlan",
			"scenario: A host that toggles block comments over a text it holds with no editor reads the edits and the selection from the plan of BlockCommentPlanner (EditorGuide)."
		),

		(
			"CodeKit.Editor: BlockCommentPlanner",
			"scenario: A host that toggles block comments over a text it holds with no editor plans the toggle with it (EditorGuide)."
		),

		(
			"CodeKit.Editor: LineCommentRequest",
			"scenario: A host that comments lines of a text it holds with no editor builds the request for LineCommentPlanner (EditorGuide)."
		),

		(
			"CodeKit.Editor: LineCommentEdit",
			"scenario: A host that comments lines of a text it holds with no editor reads the replacement and the selection from the edit of LineCommentPlanner (EditorGuide)."
		),

		(
			"CodeKit.Editor: LineCommentPlanner",
			"scenario: A host that comments lines of a text it holds with no editor plans the edit with it (EditorGuide)."
		),

		(
			"CodeKit.Editor: LineCommentSpacingStyle",
			"scenario: A host sets how a commented line follows its delimiter on LineCommentRequest or on ApplyEdit of the line comment service (EditorGuide)."
		),

		(
			"CodeKit.Editor: IndentationPlanner",
			"scenario: A host that converts the indentation of a text it holds with no editor plans the edits with it (EditorGuide)."
		),

		(
			"CodeKit.Editor: IndentationCaretMapper",
			"scenario: A host that applies the plan of IndentationPlanner itself maps its caret through the conversion with it (EditorGuide)."
		),

		(
			"CodeKit.Editor: PasteReindentPlanner",
			"scenario: A host with its own paste command, or one with no editor, plans the re-indentation of the block it inserted over the text after the paste (EditorGuide)."
		),

		(
			"CodeKit.Editor: PasteReindentRequest",
			"scenario: A host with its own paste command, or one with no editor, builds the request that carries the text after the paste and the range the paste inserted (EditorGuide)."
		),

		(
			"CodeKit.Editor: EditorViewSnapshot",
			"scenario: A host with a document that has no editor builds the view that its IEditorContextDocument returns (EditorGuide)."
		),

		(
			"CodeKit.Editor: EditorFocusMode",
			"scenario: A host that moves the caret without taking the keyboard focus passes LeaveUnchanged to ApplyLocation (EditorBindingGuide)."
		),

		(
			"CodeKit.Editor: NavigationLocationPlanner",
			"scenario: A host that applies a navigation location to an editor of its own plans the selection, the caret and the line with it (EditorUsageGuide)."
		),

		(
			"CodeKit.Editor: NavigationLocationPlan",
			"scenario: A host that applies a navigation location to an editor of its own reads the selection, the caret and the line from the plan (EditorUsageGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: IndicatorPressedEventArgs",
			"scenario: A host that shows its own popup handles IndicatorPressed on the margin of the presenter (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: ICodeActionMenu",
			"scenario: A host with another popup surface implements the menu and returns it from MenuFactory (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CodeActionMargin",
			"scenario: A host that owns the left-press gesture sets OpensOnLeftClick on the margin of the presenter (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CodeActionMenuHooks",
			"scenario: A host that restyles the menu or its items passes the hooks to the presenter (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CompletionItemAdapter",
			"scenario: A host that maps its own items wraps the shared item with the adapter in CompletionItemFactory (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CompletionPopup",
			"adopter: tomb-gate4 TextCompletionWindowStyle styles the popup that the ConfigureWindow hook hands over, and its tests close it."
		),

		("CodeKit.LanguageFeatures.Wpf: CompletionWindowPresenter", "adopter: tomb-gate4 TextEditorBase holds one to show the completion window."),
		("CodeKit.Editor.Wpf: LineStatusMarginBase", "scenario: A host that draws its own margin derives from it (EditorBindingGuide)."),

		(
			"CodeKit.LanguageFeatures.Avalonia: CompletionPopup",
			"scenario: A host that styles the list or closes the popup that the ConfigureWindow hook hands over (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: IndicatorPressedEventArgs",
			"scenario: A host that shows its own popup handles IndicatorPressed on the margin of the presenter (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: ICodeActionMenu",
			"scenario: A host with another popup surface implements the menu and returns it from MenuFactory (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CodeActionMargin",
			"scenario: A host that owns the left-press gesture sets OpensOnLeftClick on the margin of the presenter (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CodeActionMenuHooks",
			"scenario: A host that restyles the menu or its items passes the hooks to the presenter (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CompletionItemAdapter",
			"scenario: A host that maps its own items wraps the shared item with the adapter in CompletionItemFactory (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CompletionWindowPresenter",
			"scenario: An Avalonia host shows the completion window with it as the WPF twin does for tomb-gate4, and the binding parity guard keeps the surfaces equal (EditorLanguageFeaturesGuide)."
		),

		("CodeKit.Editor.Avalonia: LineStatusMarginBase", "scenario: A host that draws its own margin derives from it (EditorBindingGuide)."),
		("CodeKit.Editor: AutoClosingPairKind", "adopter: tomb-gate4 TextEditorBase sets it on the quote pairs it configures."),
		("CodeKit.Editor: CharacterMarkKind", "scenario: A host that filters or counts the marks of a scan reads the kind of each from its CharacterMark (EditorGuide)."),
		("CodeKit.Editor: CommentKind", "scenario: A host that scans comments reads it from a CommentSpan (EditorGuide)."),

		(
			"CodeKit.Editor: CommentSpanEnumerator",
			"scenario: CommentOperations.EnumerateComments returns it to a host that scans comments in one forward pass (EditorGuide)."
		),

		("CodeKit.Editor: ContinuationMarkerProbe", "adopter: tomb-gate4 ErrorDetector calls EndsWithContinuationMarker."),

		(
			"CodeKit.Editor: LanguageFoldingRules",
			"scenario: A host that folds a document builds its folding provider from the markers and the block rule that the Folding member of a LanguageConfiguration holds (EditorGuide)."
		),

		(
			"CodeKit.Editor: LanguageIndentationRules",
			"scenario: A host that declares the indentation of a language in code, not in a file, sets the rules on the IndentationRules member of a LanguageConfiguration (EditorGuide)."
		),

		(
			"CodeKit.Editor: LanguageOnEnterRule",
			"scenario: A host that declares the line-break rules of a language in code, not in a file, lists them on the OnEnterRules member of a LanguageConfiguration (EditorGuide)."
		),

		(
			"CodeKit.Text: ITextEditVersionSource",
			"adopter: tomb-gate4 TextEditorWorkspaceView implements it so a prepared batch can detect a stale document."
		),

		(
			"CodeKit.Text: TextEditPreparationIssueKind",
			"scenario: A host reads it from an issue that TextEditKernel reports for an invalid edit (TextGuide)."
		),

		(
			"CodeKit.Text: LenientTextEditPreparation",
			"scenario: TextEditKernel returns it to a host that applies the valid edits of a batch and reports the rest (TextGuide)."
		),

		(
			"CodeKit.Editor: WhitespaceOperations",
			"scenario: A host that converts the indentation of a text no editor shows, or expands every tab of it, calls it (EditorGuide)."
		),

		("CodeKit.Editor: InlineDiffLine", "scenario: InlineDiffDocument lists it for a host that maps a row of an inline diff back to the lines of the two texts (EditorGuide)."),
		("Toolkit.TextDiff: InlineDiffMode", "scenario: A host that wants a diff by character sets it on DiffOptions (TextDiffGuide)."),
		("Toolkit.TextDiff: LineComparisonMode", "scenario: A host that compares texts and ignores whitespace sets it on DiffOptions (TextDiffGuide)."),
		("Toolkit.TextDiff: MergeSegmentKind", "scenario: A MergeSegment reports it to a host that tells a conflict from an automatic merge (TextDiffGuide)."),
		("Toolkit.TextDiff: MovedBlock", "scenario: DiffResult lists it for a host that shows a block of lines that moved (TextDiffGuide)."),

		(
			"Toolkit.TextFiles: CharsetKind",
			"scenario: A tool or a host with no editor reads the indentation, line ending, charset and final-newline settings that the .editorconfig files give a file before it writes the file (DocumentStoreGuide)."
		),

		(
			"Toolkit.TextFiles: IndentStyle",
			"scenario: A tool or a host with no editor reads the indentation, line ending, charset and final-newline settings that the .editorconfig files give a file before it writes the file (DocumentStoreGuide)."
		),

		(
			"Toolkit.AsyncCoordination: DedicatedThreadDispatcher",
			"scenario: A console host or a test that has no thread with a pump creates the dispatcher and passes it to the component that marshals to a UI thread (AsyncCoordinationGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: DocumentSymbolSnapshot",
			"scenario: A host that draws its own outline or path of the caret reads the symbols and their line map from DocumentSymbolController.Snapshot (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: DocumentSymbolControllerOptions",
			"scenario: A host that waits longer or shorter after an edit before the symbols are asked for sets SettleDelay and passes it to DocumentSymbolControllerFactory.Create (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: DocumentSymbolControllerHooks",
			"scenario: A host with its own editor builds DocumentSymbolController directly and supplies the text and the detach step through it (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: SelectionRangeControllerHooks",
			"scenario: A host with its own editor builds SelectionRangeController directly and supplies the text, the selection and the step that sets it through it (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CodeActionControllerOptions",
			"scenario: A host that changes the debounce of the code-action request sets RequestDebounceDelay and passes it to CodeActionControllerFactory.Create (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: ICodeActionSelectionSource",
			"scenario: A host that builds CodeActionController without the factory implements it to report the caret, the selection and the document (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CodeEditorWorkspaceEditExtensions",
			"extension: A host that applies the document edits of a language-server workspace edit to an editor calls ApplyDocumentEdits."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: SymbolPickedEventArgs",
			"scenario: A host that runs its own navigation handles SymbolPicked on the breadcrumb bar and reads the symbol from the arguments (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: SymbolPickedEventArgs",
			"scenario: A host that runs its own navigation handles SymbolPicked on the breadcrumb bar and reads the symbol from the arguments (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: HeaderClickedEventArgs",
			"scenario: A host that scrolls or highlights by itself handles HeaderClicked on the sticky-scroll strip and reads the header from the arguments (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: HeaderClickedEventArgs",
			"scenario: A host that scrolls or highlights by itself handles HeaderClicked on the sticky-scroll strip and reads the header from the arguments (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: SnippetExpander",
			"scenario: A host whose snippets use variables passes SnippetExpander.WithVariables(...).Expand as the ExpandSnippet hook of the completion adapter (LanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CompletionPresentationState",
			"scenario: A host reads it from the controller to learn whether a list or a tooltip is showing (EditorBindingGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CompletionTriggerPolicy",
			"scenario: A host with its own typing rules sets one on CompletionControllerOptions.Triggers (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CompletionWordSpan",
			"adopter: tomb-gate4 completion session coordinators create it for the word at the caret."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: DiagnosticsSourceExtensions",
			"extension: A host that shows the diagnostics of one document calls Subscribe on its IDiagnosticsSource."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: SignatureHelpPresentationState",
			"scenario: A host reads it from the controller to learn whether a popup is showing (EditorBindingGuide)."
		),

		("Toolkit.Subprocess: IProcessHandle", "adopter: tomb-gate4 tests return it from their fake process launcher."),

		(
			"Toolkit.Subprocess: IProcessLauncher",
			"scenario: A host that drives a started process itself takes this seam, and ProcessRunner implements it beside IProcessRunner (SubprocessGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownWideContentMode",
			"scenario: A host that shows a document with wide tables in a viewer of finite width opts in to horizontal scrolling through MarkdownRenderOptions.WideContent (MarkdownGuide)."
		),

		(
			"CodeKit.Documents: FileDirectoryCreationOutcome",
			"scenario: A host that provisions the destination of a commit through its file system branches on the outcome (DocumentStoreGuide)."
		),

		(
			"CodeKit.Documents: FileDirectoryCreationResult",
			"scenario: A host that provisions the destination of a commit through its file system reads the result, and a file system that is not the local disk returns it (DocumentStoreGuide)."
		),

		(
			"CodeKit.Documents.Views: WorkspaceEditApplier",
			"scenario: A host that keeps no undo history applies a language-server edit through the applier directly (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents.Views: AttachedDocumentChangeKind",
			"scenario: A host that handles AttachedDocumentChanged itself, instead of through DocumentSynchronizer, switches on it (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents.Views: AttachedDocumentChangedEventArgs",
			"scenario: A host that handles AttachedDocumentChanged itself, instead of through DocumentSynchronizer, reads it (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents.Views: IDocumentDeleteLeaseView",
			"adopter: tomb-gate4 TextEditorWorkspaceView and StringEditorWorkspaceView implement it."
		),

		(
			"CodeKit.Documents.Views: IDocumentDispatcherView",
			"scenario: DocumentTextViewBase implements it, and a host view of its own in a window on another UI thread implements it too (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents.Views: IDocumentPublishingView",
			"scenario: DocumentTextViewBase implements it, and a host view of its own that holds typed text back implements it too (DocumentViewsGuide)."
		),

		("CodeKit.Documents.Views: DocumentViewDeleteLeaseOutcome", "adopter: tomb-gate4 TextEditorWorkspaceView reports its delete lease with it."),
		("CodeKit.Documents.Views: DocumentViewDeleteLeaseResult", "adopter: tomb-gate4 TextEditorWorkspaceView returns it from ApplyDeleteLease."),

		(
			"CodeKit.Documents.Views: DocumentViewSynchronizationIssue",
			"scenario: A host adapter for IDocumentView implements or reads the type (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentViewSynchronizationIssueKind",
			"scenario: A host that reports why a view blocked an operation reads the type (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents.Views: WorkspaceEditPlan",
			"scenario: WorkspaceEditApplyResult carries it to a host that reads why a language-server edit did not apply (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents.Views: WorkspaceEditPlanIssueKind",
			"scenario: A host that reports why a language-server edit cannot be applied reads the type (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentViewCoordinatorResult",
			"scenario: The coordinator returns it to a host that reads the common part of its operation results (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentViewOperationFailureCodes",
			"adopter: tomb-gate4 EditorDocumentController reports ViewRefreshFailed with it."
		),

		(
			"CodeKit.Documents.Views: EditorTabRestoreDecision",
			"scenario: The restorer of a host answers with it for each saved tab (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents: DocumentReplacementFailureCodes",
			"scenario: A host that applies a computed change to several tracked documents uses the change-set applier (DocumentStoreGuide)."
		),

		(
			"CodeKit.Documents: DocumentReplacementTargetOutcome",
			"scenario: A host that applies a computed change to several tracked documents uses the change-set applier (DocumentStoreGuide)."
		),

		(
			"CodeKit.Documents: DocumentReplacementTargetResult",
			"scenario: A host that applies a computed change to several tracked documents uses the change-set applier (DocumentStoreGuide)."
		),

		("CodeKit.Documents: FileReadResult", "adopter: tomb-gate4 RecycleBinWorkspaceFileSystem returns it from ReadAsync."),
		("CodeKit.Documents: FileReplacementOutcome", "adopter: tomb-gate4 WorkspaceDocumentManagerTests build replacement results with it."),
		("CodeKit.Documents: FileReplacementResult", "adopter: tomb-gate4 RecycleBinWorkspaceFileSystem returns it from WriteFileAsync."),

		(
			"Toolkit.KeyBindings.Avalonia: KeyCodeConversion",
			"scenario: A host that converts a toolkit key itself calls it, as the extension methods of the adapter do (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings.Avalonia: KeyDownHandlingOptions",
			"scenario: A host passes it to HandleKeyDown to dispatch AltGr strokes on Windows (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings.Wpf: KeyCodeConversion",
			"scenario: A host that converts a toolkit key itself calls it, as the extension methods of the adapter do (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings.Wpf: KeyDownHandlingOptions",
			"scenario: A host passes it to HandleKeyDown to dispatch auto-repeat or AltGr strokes (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings.Wpf: KeyGestureDisplayTextFormatter",
			"scenario: A WPF host whose menus show the text of WPF's own KeyGesture assigns it, so the two texts match (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings: IKeyBindingResolver",
			"scenario: A host that dispatches against its own binding source implements it alone (KeyBindingsGuide)."
		),

		("Toolkit.KeyBindings: IKeyBindingService", "adopter: tomb-gate4 MenuService and the studio lifecycle coordinator take it."),

		(
			"Toolkit.KeyBindings: IKeyDisplayTextFormatter",
			"scenario: KeyBindingServiceOptions takes it, the adapters implement it, and a host with its own display format implements it too (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingLayoutCollision",
			"scenario: A key binding editor reads each collision that GetLayoutCollisions returns and shows it as a warning (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingOverrideChord",
			"scenario: A host reads or edits it in the override document that its store round-trips (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingOverrideEntry",
			"scenario: A host reads or edits it in the override document that its store round-trips (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingOverrideStroke",
			"scenario: A host reads or edits it in the override document that its store round-trips (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingTier",
			"scenario: A host that implements IKeyBindingResolver answers about the tier that each call names (KeyBindingsGuide)."
		),

		("Lsp.Client: ILanguageServerConnection", "scenario: A host with its own transport or connection uses the seam (ClientGuide)."),
		("Lsp.Client: ILanguageServerTransport", "scenario: A host with its own transport or connection uses the seam (ClientGuide)."),
		("Lsp.Client: LanguageServerConnectRequest", "scenario: A host with its own transport or connection uses the seam (ClientGuide)."),

		(
			"Lsp.Client: LanguageServerConnectionException",
			"scenario: A host catches it to cover every connection failure of the client, and a host with a client-shaped boundary of its own derives from it to report the same family (ConsumerIntegration)."
		),

		(
			"Lsp.Provider.Abstractions: ILanguageServerCapabilitiesSource",
			"scenario: A host reads the capabilities of a provider through it after CapabilitiesChanged (ProviderAuthoring)."
		),

		(
			"CodeKit.LanguageFeatures: RenamePreview",
			"scenario: A host shows the changes of a rename to the user before it applies the edit (DocumentViewsGuide)."
		),

		(
			"CodeKit.LanguageFeatures: RenamePreviewBuilder",
			"scenario: A host builds the preview of a rename edit from the texts of the documents it names (DocumentViewsGuide)."
		),

		("CodeKit.LanguageFeatures: RenamePreviewChange", "scenario: A host lists the changes of a RenamePreviewDocument (DocumentViewsGuide)."),
		("CodeKit.LanguageFeatures: RenamePreviewDocument", "scenario: A host lists the documents of a RenamePreview (DocumentViewsGuide)."),
		("Lsp.Protocol: FileOperationPatternPayload", "wire: A host reads the record in the filters of NegotiatedFileOperations."),

		(
			"Lsp.Provider.Abstractions: FileOperationTargetExtensions",
			"extension: A host that creates, renames or deletes a file calls RunFileOperationAsync around its own work (ProviderAuthoring)."
		),

		("Lsp.Protocol: CodeActionDisabledPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: InlineCompletionInsertTextPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Provider: HostApplication", "scenario: A host names its application to the language server in the initialize request (ProviderGuide)."),
		("Lsp.Provider: ProtocolPositionConversion", "scenario: A host that holds a protocol position converts it to and from the text model (TextGuide)."),
		("Lsp.Provider: ProtocolRangeConversion", "scenario: A host that holds a protocol range converts it to and from the text model (TextGuide)."),
		("Lsp.Provider: ProtocolEditConversion", "scenario: A host that holds a protocol text edit converts it to and from the editor edits (TextGuide)."),
		("CodeKit.Text.Roslyn: RoslynTextConversion", "scenario: A host that runs Roslyn next to the text model converts its spans, changes and line positions (TextGuide)."),
		("Lsp.Protocol: CodeDescriptionPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: OptionalVersionedTextDocumentIdentifier", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: SymbolLocationPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Toolkit.Undo: IUndoEntry", "scenario: A host records a change that no pair of delegates describes, such as a rename across files, as an entry of a class of its own (UndoGuide)."),
		("Toolkit.Undo: UndoReadiness", "scenario: An entry tells the history whether it can run now, must wait for a condition or can never run again (UndoGuide)."),
		("Toolkit.Undo: UndoReadinessKind", "scenario: A host reads which of the three answers an entry gave when it shows why an undo was refused (UndoGuide)."),
		("Toolkit.Undo: UndoRefusedException", "scenario: An entry that finds its precondition missing before its first change refuses with this exception, so the run ends as a refusal and no barrier (UndoGuide)."),
		("Toolkit.Undo: UndoHistory", "scenario: A host keeps the undo and redo of a document, a tree or a level in one history, shows its next description in a menu and marks its saved point (UndoGuide)."),
		("Toolkit.Undo: UndoTracker", "scenario: A host holds the histories of all its contexts in one tracker, opens the groups of its user actions and tells it which history has the focus (UndoGuide)."),
		("Toolkit.Undo: UndoGroup", "scenario: A host disposes the group that it opened for one user action, so every change of that action is one step (UndoGuide)."),
		("Toolkit.Undo: UndoCaptureRequest", "scenario: A host describes how to read, apply and check the state that a change replaces, instead of writing an entry class for it (UndoGuide)."),
		("Toolkit.Undo: UndoCaptureHandle", "scenario: A host commits the capture of a change when the change succeeded and disposes it when the change failed (UndoGuide)."),
		("Toolkit.Undo: UndoEntryFactory", "scenario: A host records a change from two delegates, or from one when the change has no way back (UndoGuide)."),
		("Toolkit.Undo: UndoHistoryOptions", "scenario: A host sets the depth, the byte budget and the dispatcher of one history (UndoGuide)."),
		("Toolkit.Undo: UndoTrackerOptions", "scenario: A host that keys its histories by document passes the identity comparer of its document store (UndoGuide)."),
		("Toolkit.Undo: UndoOutcome", "scenario: A host reads how an undo or a redo ended, so it tells a refusal from a failure (UndoGuide)."),
		("Toolkit.Undo: UndoResult", "scenario: A host shows the message of a refusal and the entries that block a spanning step (UndoGuide)."),
		("Toolkit.Undo: RunCompletedEventArgs", "scenario: A host handler of the RunCompleted event reports a refused undo that no command run reports (UndoGuide).")
	);
}
