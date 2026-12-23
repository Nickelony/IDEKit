namespace Nickelony.Repository.Tests;

public sealed partial class PublicSurfaceGuardTests
{
	// A public type that no library or sample of the repository names in code, keyed "{project below Nickelony}: {type}".
	// Each reason opens with one of the keys in s_reasonKeys.
	private static readonly AllowList s_unconsumedTypes = new(
		"unconsumed public types",

		("Toolkit.AtomicFiles: ExclusiveFileLockResult", "scenario: A host reads who holds a project folder from the result of the lock attempt (AtomicFilesGuide)."),

		("Toolkit.AsyncCoordination: KeyedTurnGate", "scenario: A host serializes the read-modify-write of one file per path inside its process (AsyncCoordinationGuide)."),

		("Toolkit.AsyncCoordination: CrossProcessGate", "scenario: Two programs that work in one folder take turns through a named mutex keyed by the folder (AsyncCoordinationGuide)."),

		("Toolkit.AtomicFiles: ExclusiveFileLock", "scenario: A host refuses to open a project folder that another process holds and names who holds it (AtomicFilesGuide)."),

		("Toolkit.AtomicFiles: ExclusiveFileLockOutcome", "scenario: A host branches on whether it holds the lock, another process does, or no lock could be made (AtomicFilesGuide)."),

		("Toolkit.Windowing.Wpf: WindowCloseGateExtensions", "scenario: A WPF host holds its main window open for a review of unsaved work through AttachCloseGate (WindowingGuide)."),

		(
			"Toolkit.QuickPick: InMemoryQuickPickRecentStore",
			"adopter: tomb-gate4 TombLib.Workbench PaletteHost and the TombIDE CommandCenterViewModel keep the recent items of their quick pick controllers for the life of the process through it, so a controller created later starts with what the earlier ones saved."
		),

		("Toolkit.Windowing.Avalonia: WindowCloseGateExtensions", "scenario: An Avalonia host holds its main window open for a review of unsaved work through AttachCloseGate (WindowingGuide)."),

		("Toolkit.QuickPick.Wpf: QuickPickRowList", "scenario: A host restyles the rows and the list of a quick pick box with a style or a control theme for this type (QuickPickGuide)."),

		("Toolkit.QuickPick.Avalonia: QuickPickRowList", "scenario: A host restyles the rows and the list of a quick pick box with a style or a control theme for this type (QuickPickGuide)."),

		("Toolkit.AsyncCoordination: ImmediateProgress", "scenario: A host that wants the reports of an operation in order, on the reporting thread, passes it where Progress would post them (AsyncCoordinationGuide)."),
		("Toolkit.AsyncCoordination: DispatchedProgress", "scenario: A host that wants the reports of an operation in order, run on its UI thread after the report returns, passes it where Progress would post them (AsyncCoordinationGuide)."),

		("Toolkit.ArchiveExtraction: ArchiveExtractionOptions", "scenario: A host that unpacks a downloaded engine or a plugin trims a prefix and filters the entries through this record (ArchiveExtractionGuide)."),

		("Toolkit.ArchiveExtraction: ArchiveExtractionProgress", "scenario: A host shows the progress of an extraction from the reports it passes to the extractor (ArchiveExtractionGuide)."),

		("Toolkit.ArchiveExtraction: ArchiveExtractionResult", "scenario: A host reads how many files an extraction wrote and skipped from the result of the extractor (ArchiveExtractionGuide)."),

		("Toolkit.ArchiveExtraction: ArchiveExtractor", "scenario: A host unpacks a zip archive into a folder without letting an entry escape it (ArchiveExtractionGuide)."),

		("Toolkit.ArchiveExtraction: ConfinedPathResolver", "scenario: A host that unpacks another format resolves the entry paths with the same confinement rule (ArchiveExtractionGuide)."),

		("Toolkit.RecycleBin: ShellRecycleBin", "scenario: A Windows host sends a deleted file or folder to the recycle bin and never deletes permanently (RecycleBinGuide)."),

		(
			"Toolkit.RecycleBin: RecycleResult",
			"scenario: A Windows host reads from the result of the send whether the item is in the recycle bin, and keeps its place there as the token of a restore (RecycleBinGuide)."
		),

		(
			"Toolkit.RecycleBin: RecycleOutcome",
			"scenario: A Windows host tells an item that is in the recycle bin from one that stayed or whose place is unknown (RecycleBinGuide)."
		),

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
			"scenario: A host that finds in an editor of its own, with a controller it drives itself, adds the renderer to the text view and gets the fills of the matches from the keys (EditorNavigationGuide)."
		),

		(
			"CodeKit.Editor.Avalonia: FindMatchRenderer",
			"scenario: A host that finds in an editor of its own, with a controller it drives itself, adds the renderer to the text view and gets the fills of the matches from the keys (EditorNavigationGuide)."
		),

		(
			"CodeKit.Editor.Wpf: EditorGutterOptions",
			"scenario: A host sets the space around the line numbers and before the text, or keeps the dotted line of the engine, where the sample takes the defaults (EditorUsageVisualsGuide)."
		),

		(
			"CodeKit.Editor.Avalonia: EditorGutterOptions",
			"scenario: A host sets the space around the line numbers and before the text, or keeps the dotted line of the engine, where the sample takes the defaults (EditorUsageVisualsGuide)."
		),

		(
			"CodeKit.Editor.Wpf: FoldingChevronMode",
			"scenario: A host that wants the chevrons of expanded folds on at all times or never sets ExpandedChevrons on the margin (EditorUsageVisualsGuide)."
		),

		(
			"CodeKit.Editor.Avalonia: FoldingChevronMode",
			"scenario: A host that wants the chevrons of expanded folds on at all times or never sets ExpandedChevrons on the margin (EditorUsageVisualsGuide)."
		),

		(
			"CodeKit.Editor.Wpf: AutoClosingService",
			"scenario: A host that acts on the result of each typed pair, such as a typing trigger of its own, calls the service from handlers of its own instead of the session (EditorUsageGuide)."
		),

		(
			"CodeKit.Editor.Avalonia: AutoClosingService",
			"scenario: A host that acts on the result of each typed pair, such as a typing trigger of its own, calls the service from handlers of its own instead of the session (EditorUsageGuide)."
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
			"CodeKit.Editor: EditorSelectionMapper",
			"scenario: A host formatter service takes the new caret and selection from it after a batch of edits (EditorSharingPerBindingGuide)."
		),

		(
			"CodeKit.Editor: LineReplacementSelectionMode",
			"scenario: A host editor binding tells a line replacement whether the result stays selected or collapses to a caret (EditorBindingGuide)."
		),

		(
			"CodeKit.Editor: LineScrollingMode",
			"scenario: A host editor binding tells a line edit whether the view scrolls to the edited line (EditorBindingGuide)."
		),

		(
			"CodeKit.Editor: TextEditRequest",
			"scenario: A host editor binding applies the edit command to the document of its control (TextGuide)."
		),

		(
			"CodeKit.Editor: FindReplaceOperations",
			"scenario: A host runs an engine-free search or replace over a string with the rules of the find box (EditorNavigationGuide)."
		),

		(
			"CodeKit.Editor: RegexFindQuery",
			"scenario: A host runs an engine-free search or replace over a string with the rules of the find box (EditorNavigationGuide)."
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
			"CodeKit.LanguageFeatures.Wpf: SemanticTokensColorizer",
			"scenario: A WPF host that pushes tokens of its own adds the colorizer to the text view and calls SetTokens (EditorLanguageFeaturesDecorationsGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: SemanticTokensColorizer",
			"scenario: An Avalonia host that pushes tokens of its own adds the colorizer to the text view and calls SetTokens (EditorLanguageFeaturesDecorationsGuide)."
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
			"scenario: A shortcut editor names the command that owns a colliding chord before it asks to take the chord over (KeyBindingsCustomizationGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingServiceExtensions",
			"extension: A shortcut editor calls AddBindingAsync and RemoveBindingAsync on the service to edit one binding at a time (KeyBindingsCustomizationGuide)."
		),

		(
			"Toolkit.KeyBindings: InMemoryKeyBindingOverrideStore",
			"scenario: A host with no settings file keeps the overrides of the session in memory, and one that saves them when the session ends reads them with GetOverrides (KeyBindingsCustomizationGuide)."
		),

		(
			"Toolkit.Commands.Mcp.Lua: LuaScriptToolFactory",
			"scenario: A host lets an agent batch many commands in one call by adding the script tool to the bridge (CommandsAgentToolsGuide)."
		),

		(
			"Toolkit.Commands.Mcp.Lua: LuaScriptToolOptions",
			"scenario: A host bounds the run time and the command count of the scripts an agent sends (CommandsAgentToolsGuide)."
		),

		(
			"Toolkit.Commands.Mcp: AgentConnectedEventArgs",
			"scenario: A host shows that an agent is attached to the bridge and reads the number of its session (CommandsAgentBridgeGuide)."
		),

		(
			"Toolkit.Commands.Mcp: AgentDisconnectedEventArgs",
			"scenario: A host tells the user that an agent left the bridge and reads the number of its session (CommandsAgentBridgeGuide)."
		),

		(
			"Toolkit.Commands.Mcp: AcceptLoopStoppedEventArgs",
			"scenario: A host that learns the accept loop stopped reads the failure and starts the bridge again (CommandsAgentBridgeGuide)."
		),

		(
			"Toolkit.Commands.Mcp: CommandMcpShellKind",
			"scenario: A host whose users paste the setup text into a shell other than the one of the platform, such as PowerShell on Linux, names that shell for the quoting of the command lines (CommandsAgentBridgeGuide)."
		),

		(
			"Toolkit.TreeList: TreeListChangeKind",
			"scenario: A host with its own source tells the controller to reload one item, the roots, or to give an item a new key after it changed (TreeListGuide)."
		),

		(
			"Toolkit.FileOperations: FileNameStyle",
			"scenario: A host that stores its files on one known system checks names by the rules of that system instead of the portable ones (FileOperationsGuide)."
		),

		(
			"Toolkit.FileOperations: FolderFileTrash",
			"scenario: A host that keeps deleted items in a trash folder of its own gives the service a FolderFileTrash, so a delete undoes (FileOperationsGuide)."
		),

		(
			"Toolkit.FileOperations: WritableFileTreeFileSystemDecorator",
			"scenario: A host that sends a delete to the recycle bin, or changes any other single operation of its file system, derives from it and overrides that member (FileOperationsGuide)."
		),

		(
			"CodeKit.Documents.Views.FileOperations: DocumentFileOperationMessages",
			"scenario: A host that translates the failures of its document file system and the refusals of its participant fills this record from its localizer and passes it to both (FileOperationsGuide)."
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
			"Toolkit.NativeIcons: IcoCodec",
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
			"Toolkit.NativeIcons: ExecutableIconOptions",
			"scenario: A build tool writes the icon of a launcher under the group id and image ids that its own tooling expects (ShellIntegrationGuide)."
		),

		(
			"Toolkit.Imaging.Tga: TgaCodec",
			"scenario: A level editor reads the TGA textures of a project and writes them back, listing the codec last because a TGA file has no signature (ImagingGuide)."
		),

		(
			"Toolkit.Imaging.Png: PngEncodeOptions",
			"scenario: A texture editor saves on every edit, so it picks the fast mode and the BGRA entry that its own pixel buffer needs (ImagingGuide)."
		),

		(
			"Toolkit.Imaging.Png: PngEncodeMode",
			"scenario: A texture editor that saves on every edit and an icon tool that saves once pick the fast and the smallest mode (ImagingGuide)."
		),

		(
			"Toolkit.Imaging.Tga: TgaEncodeOptions",
			"scenario: A host that writes a TGA texture chooses run-length coding of the rows to shrink a flat image (ImagingGuide)."
		),

		(
			"Toolkit.Imaging.Pcx: PcxCodec",
			"scenario: An IDE shows the PCX pictures of a project and writes a picture as the 8-bit or the 24-bit form (ImagingGuide)."
		),

		(
			"Toolkit.Imaging.Psd: PsdDecoder",
			"scenario: A level editor imports the flattened image of a PSD texture and tells the user to save the file with Maximize Compatibility on when it holds none (ImagingGuide)."
		),

		(
			"Toolkit.Imaging: ImageDecoderOperations",
			"scenario: A host that reads textures in several formats lists the decoders it supports and decodes each file with the first that recognizes it (ImagingGuide)."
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
			"Toolkit.SingleInstance: SingleInstanceGateOptions",
			"scenario: A desktop host passes the handlers of a hand-over and of a request to close, its dispatcher and its fault report when it takes the name (SingleInstanceGuide)."
		),

		(
			"Toolkit.SingleInstance: SingleInstanceAcquireResult",
			"scenario: A desktop host reads whether it owns the name, and takes the gate of the owner, from the result of taking the name (SingleInstanceGuide)."
		),

		(
			"Toolkit.SingleInstance: SingleInstanceAcquireOutcome",
			"scenario: A desktop host decides whether to run, to hand its command line over or to start without the gate from how taking the name ended (SingleInstanceGuide)."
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
			"Toolkit.ColorPicker.Wpf: SwatchActionRequestedEventArgs",
			"scenario: A WPF host reads the palette, the slot and the action of a gesture on a grid it hosts (ColorPickerGuide)."
		),

		(
			"Toolkit.ColorPicker.Avalonia: SwatchActionRequestedEventArgs",
			"scenario: An Avalonia host reads the palette, the slot and the action of a gesture on a grid it hosts (ColorPickerGuide)."
		),

		(
			"Toolkit.Dialogs: DialogViewModelBase",
			"scenario: A host derives the view model of a dialog from the base, which supplies accept, cancel, validation and a busy state (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Wpf: DialogFrame",
			"scenario: A WPF host retemplates the frame of a dialog, sets its corner radius, or shows a frame of its own around a view (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Wpf: DialogOwnerResolver",
			"scenario: A WPF host builds the service with the standard owner resolver, or hands it to a resolver of its own as the one to fall back on (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Wpf: DialogsResourceKeys",
			"scenario: A WPF host merges the Dark theme of the dialog or overrides a key of its frame (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Wpf: DialogService",
			"scenario: A WPF host constructs the service over a view locator and registers it for its view models (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Wpf: DialogServiceOptions",
			"scenario: A WPF host sets the texts of the dialog buttons and the window settings that every dialog starts from (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Wpf: DialogViewLocator",
			"scenario: A WPF host registers the view of each dialog view model, or leaves a view model to the data template of the application (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Avalonia: DialogFrame",
			"scenario: A Avalonia host retemplates the frame of a dialog, sets its corner radius, or shows a frame of its own around a view (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Avalonia: DialogOwnerResolver",
			"scenario: A Avalonia host builds the service with the standard owner resolver, or hands it to a resolver of its own as the one to fall back on (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Avalonia: DialogsResourceKeys",
			"scenario: A Avalonia host merges the Dark theme of the dialog or overrides a key of its frame (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Avalonia: DialogService",
			"scenario: A Avalonia host constructs the service over a view locator and registers it for its view models (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Avalonia: DialogServiceOptions",
			"scenario: A Avalonia host sets the texts of the dialog buttons and the window settings that every dialog starts from (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Avalonia: DialogViewLocator",
			"scenario: A Avalonia host registers the view of each dialog view model, or leaves a view model to the data template of the application (DialogsGuide)."
		),

		(
			"Toolkit.Modal: ModalOutcome",
			"scenario: A view model reads whether a modal ended with an answer of its content or with a close before it (ModalGuide)."
		),

		(
			"Toolkit.Modal.Wpf: ModalResourceKeys",
			"scenario: A WPF host merges the Dark theme of the modal or overrides a key of its overlay (ModalGuide)."
		),

		(
			"Toolkit.Modal.Avalonia: ModalResourceKeys",
			"scenario: An Avalonia host adds the theme of the modal to its styles or overrides a key of its overlay (ModalGuide)."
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
			"scenario: A WPF host writes the template of a row of the box from the model of a row, or fills a box that no presenter drives with models of its own (QuickPickGuide)."
		),

		(
			"Toolkit.QuickPick.Avalonia: QuickPickRowModel",
			"scenario: An Avalonia host writes the template of a row of the box from the model of a row, or fills a box that no presenter drives with models of its own (QuickPickGuide)."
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
			"Toolkit.OperationTracking: OperationState",
			"scenario: A progress surface of a host tells a running operation from one that completed, failed or was canceled (OperationTrackingGuide)."
		),

		(
			"Toolkit.Commands: CommandRunStartedEventArgs",
			"scenario: A host handler of the CommandRunStarted event of the command runner reads the request and the operation id of a run that is about to start (CommandsGuide)."
		),

		(
			"Toolkit.Settings: ChangedEventArgs",
			"scenario: A host handler of the Changed event of a settings store reads the load that replaced the document from it (SettingsGuide)."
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
			"Toolkit.AtomicFiles: AtomicWriteException",
			"scenario: A host that extracts or writes a file catches a publish of unknown effect by its Outcome and adds what it knows, such as the program that holds the file (AtomicFilesGuide)."
		),

		(
			"Toolkit.Settings: JsonSettingsConflictPolicy",
			"scenario: Two processes of one application save the same settings file, and the host picks the policy that merges a save with the other's changes (SettingsGuide)."
		),

		(
			"Toolkit.Settings: JsonSettingsMismatchPolicy",
			"scenario: A host keeps the rest of a hand-edited settings file when one value has the wrong kind, and picks the policy that gives that property its default (SettingsGuide)."
		),

		(
			"Toolkit.Settings: JsonSettingsPropertyIssue",
			"scenario: A host lists the properties of a settings file that took their default, from the load result, so the user can fix them (SettingsGuide)."
		),

		("Toolkit.Localization: FolderLocalizationFileSource", "scenario: A host reads its language folders with it (LocalizationGuide)."),

		(
			"Toolkit.Localization: ILocalizationFileSource",
			"scenario: A host that keeps its localization files in resources or in memory implements it (LocalizationGuide)."
		),

		("Toolkit.Localization: KeyCheckReport", "scenario: A test of a host reads the unresolved keys from it (LocalizationGuide)."),

		(
			"Toolkit.Localization: LocalizationKeyCheck",
			"scenario: A test of a host checks the keys of its XAML files against the loaded language (LocalizationGuide)."
		),

		("Toolkit.Localization: LocalizationIssue", "scenario: A host logs the defects that the localizer reports (LocalizationGuide)."),
		("Toolkit.Localization: LocalizationIssueKind", "scenario: A host branches on the kind of a reported defect (LocalizationGuide)."),

		(
			"Toolkit.Localization: LocalizerOptions",
			"scenario: A host sets the preloaded files and the fallback language tag of its localizer (LocalizationGuide)."
		),

		("Toolkit.Localization: PseudoLocalizer", "scenario: A host generates a pseudo-language to test its layout (LocalizationGuide)."),

		(
			"Toolkit.Localization: IssueReportedEventArgs",
			"scenario: A host handler of the IssueReported event reads the defect from it (LocalizationGuide)."
		),

		("Toolkit.Localization: ScopedLocalizer", "scenario: A view model reads its strings through the scope of its type (LocalizationGuide)."),
		("Toolkit.Localization.Wpf: LocalizeExtension", "scenario: A XAML file of a host writes the Localize markup extension (LocalizationGuide)."),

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
			"adopter: tomb-gate4 SearchableComboBox, SearchWindow, ContentBrowserViewModel, FormFunctionList and PopUpSearch read the distance of the best occurrence through Levenshtein.DistanceSubstring, which ApproximateMatcher replaces."
		),

		(
			"Toolkit.FuzzyMatching: ApproximateMatcher",
			"adopter: tomb-gate4 SearchableComboBox, SearchWindow, ContentBrowserViewModel, FormFunctionList and PopUpSearch compare the distance of the best occurrence with their own threshold through Levenshtein.DistanceSubstring, which ApproximateMatcher replaces."
		),

		(
			"Toolkit.FuzzyMatching: EditDistanceCalculator",
			"scenario: A host that compares a typed name with one known name, such as a setting key with its default spelling, measures the edits within a bound of its own (FuzzyMatchingGuide)."
		),

		(
			"Toolkit.FuzzyMatching: NameSuggester",
			"scenario: A host that rejects an unknown setting key, command-line switch or command id offers the nearest known name from the known set (FuzzyMatchingGuide)."
		),

		(
			"Toolkit.FuzzyMatching: NameSuggestion",
			"scenario: A host that offers several known names for a mistyped one reads each name and its distance from the list of NameSuggester (FuzzyMatchingGuide)."
		),

		(
			"CodeKit.Editor: BookmarkSidecarStore",
			"scenario: A host with no workspace keeps the bookmarks of each document in a sidecar file next to it (EditorNavigationGuide)."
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
			"scenario: A host that loads scripts or plugins registers their commands while it runs and removes them again through the handle (CommandsSurfacesGuide)."
		),

		(
			"Toolkit.QuickPick.Commands: CommandQuickPickOptions",
			"scenario: A host translates the texts of the palette, or lists the query commands, through it (QuickPickPaletteGuide)."
		),

		(
			"Lsp.Provider: LanguageServerClientCapabilitiesBuilder",
			"scenario: A host that adopts a client it built itself with LanguageServerFeatureProvider.Create builds the capability payload with it (ProviderAuthoringRecipeGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: GoToLineQuickPickOptions",
			"scenario: A host that localizes the texts of the go to line mode passes it to GoToLineQuickPickProvider (QuickPickSymbolsGuide)."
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
			"CodeKit.Editor: IndentationConversionPlanner",
			"scenario: A host that converts the indentation of a text it holds with no editor plans the edits with it (EditorIndentationGuide)."
		),

		(
			"CodeKit.Editor: IndentationCaretMapper",
			"scenario: A host that applies the plan of IndentationConversionPlanner itself maps its caret through the conversion with it (EditorIndentationGuide)."
		),

		(
			"CodeKit.Editor: PasteReindentPlanner",
			"scenario: A host with its own paste command, or one with no editor, plans the re-indentation of the block it inserted over the text after the paste (EditorIndentationGuide)."
		),

		(
			"CodeKit.Editor: PasteReindentRequest",
			"scenario: A host with its own paste command, or one with no editor, builds the request that carries the text after the paste and the range the paste inserted (EditorIndentationGuide)."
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
			"scenario: A host that shows its own popup handles IndicatorPressed on the margin of the presenter (EditorLanguageFeaturesActionsGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: ICodeActionMenu",
			"scenario: A host with another popup surface implements the menu and returns it from MenuFactory (EditorLanguageFeaturesActionsGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CodeActionMargin",
			"scenario: A host that owns the left-press gesture sets OpenOnLeftClick on the margin of the presenter (EditorLanguageFeaturesActionsGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CodeActionMenuHooks",
			"scenario: A host that restyles the menu or its items passes the hooks to the presenter (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CompletionItemAdapter",
			"scenario: A host that maps its own items wraps the shared item with the adapter in CompletionDataFactory (EditorLanguageFeaturesCompletionGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CompletionPopup",
			"scenario: A host that styles the list or closes the popup that the ConfigurePopup hook hands over (EditorLanguageFeaturesCompletionGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CompletionPopupPresenter",
			"scenario: A host reads whether the popup is open and learns of its closing through PopupClosed (EditorLanguageFeaturesCompletionGuide)."
		),

		("CodeKit.Editor.Wpf: LineStatusMarginBase", "scenario: A host that draws its own margin derives from it (EditorBindingGuide)."),

		(
			"CodeKit.LanguageFeatures.Avalonia: CompletionPopup",
			"scenario: A host that styles the list or closes the popup that the ConfigurePopup hook hands over (EditorLanguageFeaturesCompletionGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: IndicatorPressedEventArgs",
			"scenario: A host that shows its own popup handles IndicatorPressed on the margin of the presenter (EditorLanguageFeaturesActionsGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: ICodeActionMenu",
			"scenario: A host with another popup surface implements the menu and returns it from MenuFactory (EditorLanguageFeaturesActionsGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CodeActionMargin",
			"scenario: A host that owns the left-press gesture sets OpenOnLeftClick on the margin of the presenter (EditorLanguageFeaturesActionsGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CodeActionMenuHooks",
			"scenario: A host that restyles the menu or its items passes the hooks to the presenter (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CompletionItemAdapter",
			"scenario: A host that maps its own items wraps the shared item with the adapter in CompletionDataFactory (EditorLanguageFeaturesCompletionGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CompletionPopupPresenter",
			"scenario: A host reads whether the popup is open and learns of its closing through PopupClosed (EditorLanguageFeaturesCompletionGuide)."
		),

		("CodeKit.Editor.Avalonia: LineStatusMarginBase", "scenario: A host that draws its own margin derives from it (EditorBindingGuide)."),

		(
			"CodeKit.Editor: AutoClosingPairKind",
			"adopter: tomb-gate4 ScriptAutoClosingSwitches (TombLib.Scripting.Wpf) reads it to tell a quote pair from a bracket pair."
		),

		(
			"CodeKit.Editor: CharacterMarkKind",
			"scenario: A host that filters or counts the marks of a scan reads the kind of each from its CharacterMark (EditorGuide)."
		),

		("CodeKit.Editor: CommentKind", "scenario: A host that scans comments reads it from a CommentSpan (EditorGuide)."),

		(
			"CodeKit.Editor: CommentSpanEnumerator",
			"scenario: CommentOperations.EnumerateComments returns it to a host that scans comments in one forward pass (EditorGuide)."
		),

		(
			"CodeKit.Editor: LanguageConfigurationReadResult",
			"scenario: A host that reads a language configuration that a user edits branches on the configuration or the issue of the result (EditorGuide)."
		),

		(
			"CodeKit.Editor: LanguageManifestReadResult",
			"scenario: A host that reads the manifest of an extension that a user adds branches on the definitions or the issue of the result (EditorGuide)."
		),

		(
			"CodeKit.Editor: LanguageReadIssue",
			"scenario: A host reports the member and the caught exception of a language file that it could not read from the issue of the result (EditorGuide)."
		),

		(
			"CodeKit.Editor: ContinuationMarkerProbe",
			"scenario: A host that joins continued lines (Visual Basic _ , MATLAB ...) asks whether the code of a line ends with the marker, comments ignored (EditorGuide)."
		),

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
			"CodeKit.Editor: IndentationCaretMode",
			"scenario: A host passes Anchored to a conversion of the indentation to let the anchors of the engine place the caret, instead of keeping its visual column (EditorUsageEditingGuide)."
		),

		(
			"CodeKit.Text: ITextEditVersionSource",
			"scenario: A view of a document that shows no editor takes part in the edit-target contract through the read half of ITextEditVersionTarget, which hands out the change stamp (EditorUsageGuide)."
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

		(
			"CodeKit.Editor: InlineDiffLine",
			"scenario: InlineDiffDocument lists it for a host that maps a row of an inline diff back to the lines of the two texts (EditorProblemsAndDiffGuide)."
		),

		("Toolkit.TextDiff: InlineDiffMode", "scenario: A host that wants a diff by character sets it on DiffOptions (TextDiffGuide)."),

		(
			"Toolkit.TextDiff: LineComparisonMode",
			"scenario: A host that compares texts and ignores whitespace sets it on DiffOptions (TextDiffGuide)."
		),

		(
			"Toolkit.TextDiff: MergeSegmentKind",
			"scenario: A MergeSegment reports it to a host that tells a conflict from an automatic merge (TextDiffGuide)."
		),

		("Toolkit.TextDiff: MovedBlock", "scenario: DiffResult lists it for a host that shows a block of lines that moved (TextDiffGuide)."),

		(
			"Toolkit.EditorConfig: CharsetKind",
			"scenario: A tool or a host with no editor reads the indentation, line ending, charset and final-newline settings that the .editorconfig files give a file before it writes the file (DocumentStoreFileSystemGuide)."
		),

		(
			"Toolkit.EditorConfig: IndentStyle",
			"scenario: A tool or a host with no editor reads the indentation, line ending, charset and final-newline settings that the .editorconfig files give a file before it writes the file (DocumentStoreFileSystemGuide)."
		),

		(
			"Toolkit.WorkspaceState: WorkspaceStateStoreOptions",
			"scenario: A host that keeps its state folder in the workspace hides the folder and writes an ignore file for version control when the first write creates it, also for a state folder that is nested (WorkspaceStateGuide)."
		),

		(
			"Toolkit.AsyncCoordination: DedicatedThreadDispatcher",
			"scenario: A console host or a test that has no thread with a pump creates the dispatcher and passes it to the component that marshals to a UI thread (AsyncCoordinationGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: DocumentSymbolSnapshot",
			"scenario: A host that draws its own outline or path of the caret reads the symbols and their line map from DocumentSymbolController.Snapshot (EditorLanguageFeaturesNavigationGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: DocumentSymbolControllerOptions",
			"scenario: A host that waits longer or shorter after an edit before the symbols are asked for sets DebounceDelay and passes it to DocumentSymbolControllerFactory.Create (EditorLanguageFeaturesNavigationGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: DocumentSymbolControllerHooks",
			"scenario: A host with its own editor builds DocumentSymbolController directly and supplies the text and the detach step through it (EditorLanguageFeaturesNavigationGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: SelectionRangeControllerHooks",
			"scenario: A host with its own editor builds SelectionRangeController directly and supplies the text, the selection and the step that sets it through it (EditorLanguageFeaturesNavigationGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CodeActionControllerOptions",
			"scenario: A host that changes the debounce of the code-action request sets DebounceDelay and passes it to CodeActionControllerFactory.Create (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: ICodeActionEditorContextSource",
			"scenario: A host that builds CodeActionController without the factory implements it to report the caret, the selection and the document (EditorLanguageFeaturesGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CodeEditorWorkspaceEditExtensions",
			"extension: A host that applies the document edits of a language-server workspace edit to an editor calls ApplyDocumentEdits."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: SymbolActivatedEventArgs",
			"scenario: A host that runs its own navigation handles SymbolActivated on the breadcrumb bar and reads the symbol from the arguments (EditorLanguageFeaturesNavigationGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: SymbolActivatedEventArgs",
			"scenario: A host that runs its own navigation handles SymbolActivated on the breadcrumb bar and reads the symbol from the arguments (EditorLanguageFeaturesNavigationGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: HeaderActivatedEventArgs",
			"scenario: A host that scrolls or highlights by itself handles HeaderActivated on the sticky-scroll strip and reads the header from the arguments (EditorLanguageFeaturesNavigationGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: HeaderActivatedEventArgs",
			"scenario: A host that scrolls or highlights by itself handles HeaderActivated on the sticky-scroll strip and reads the header from the arguments (EditorLanguageFeaturesNavigationGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: SnippetExpander",
			"scenario: A host whose snippets use variables passes SnippetExpander.WithVariables(...).Expand as the ExpandSnippet hook of the completion adapter (LanguageFeaturesCompletionGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CompletionPresentationState",
			"scenario: A host reads it from the controller to learn whether a list or a tooltip is showing (EditorBindingGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CompletionTriggerPolicy",
			"scenario: A host with its own typing rules sets one on CompletionControllerOptions.Triggers (EditorLanguageFeaturesCompletionGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CompletionWordSpan",
			"scenario: A host with its own word rule returns one from the CompletionWordLocator it gives CompletionSessionKernel (EditorLanguageFeaturesCompletionPopupGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: DiagnosticsSourceExtensions",
			"extension: A host that shows the diagnostics of one document calls Subscribe on its IDiagnosticsSource."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: SignatureHelpPresentationState",
			"scenario: A host reads it from the controller to learn whether a popup is showing (EditorBindingGuide)."
		),

		(
			"Toolkit.Subprocess: IProcessHandle",
			"scenario: A host that drives a started process itself, or fakes the launcher for it, takes this handle (SubprocessGuide)."
		),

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
			"CodeKit.Documents: DocumentEncodingContext",
			"scenario: A host that picks the candidate encodings of a file by its path or its bytes sets DocumentOpenOptions.SelectNoBomEncodings and reads the context (DocumentStoreFileSystemGuide)."
		),

		(
			"CodeKit.Documents.Views.Wpf: EditorUndoRecorderOptions",
			"scenario: A host whose users type fast turns the merge of typed characters into one step off, or widens its window (DocumentViewsHistoryGuide)."
		),

		(
			"CodeKit.Documents.Views.Avalonia: EditorUndoRecorderOptions",
			"scenario: A host whose users type fast turns the merge of typed characters into one step off, or widens its window (DocumentViewsHistoryGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentViewCoordinatorOpenOutcome",
			"scenario: A host that opens a document with a view switches on how the open ended when it needs more than Succeeded (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentTextViewConflictPolicy",
			"scenario: A host that answers every conflict between typed text and another writer's text the same way sets the policy instead of handling ConflictChanged (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentDraftRestorerOptions",
			"scenario: A host that asked the user before it restores a draft over a changed file sets RestoreOverChangedFile (DocumentViewsHistoryGuide)."
		),

		(
			"CodeKit.Documents.Views: ResourceOperationResult",
			"scenario: A host that reports a language-server edit with file operations reads each step of the result (DocumentViewsEditsGuide)."
		),

		(
			"CodeKit.Documents.Views: ResourceOperationOutcome",
			"scenario: A host that reports a language-server edit with file operations switches on how each step ended (DocumentViewsEditsGuide)."
		),

		(
			"CodeKit.Documents.Views: WorkspaceEditConfirmationOutcome",
			"scenario: A host that sets the confirmation hook of the applier reads how the confirmation of an edit ended (DocumentViewsEditsGuide)."
		),

		(
			"CodeKit.Documents.Views: AttachedDocumentChangeKind",
			"scenario: A host that handles AttachedDocumentChanged itself, instead of through DocumentSynchronizer, switches on it (DocumentViewsEditsGuide)."
		),

		(
			"CodeKit.Documents.Views: AttachedDocumentChangedEventArgs",
			"scenario: A host that handles AttachedDocumentChanged itself, instead of through DocumentSynchronizer, reads it (DocumentViewsEditsGuide)."
		),

		(
			"CodeKit.Documents.Views: IDocumentDeleteLeaseView",
			"scenario: A host view that implements IDocumentView without DocumentTextViewBase implements it and reports its delete lease with the outcome and the result (DocumentViewsLifecycleGuide)."
		),

		(
			"CodeKit.Documents.Views: IDocumentDispatcherView",
			"scenario: DocumentTextViewBase implements it, and a host view of its own in a window on another UI thread implements it too (DocumentViewsLifecycleGuide)."
		),

		(
			"CodeKit.Documents.Views: IDocumentPublishingView",
			"scenario: DocumentTextViewBase implements it, and a host view of its own that holds typed text back implements it too (DocumentViewsLifecycleGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentViewDeleteLeaseOutcome",
			"scenario: A host view that implements IDocumentView without DocumentTextViewBase implements IDocumentDeleteLeaseView and reports its delete lease with the outcome and the result (DocumentViewsLifecycleGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentViewDeleteLeaseResult",
			"scenario: A host view that implements IDocumentView without DocumentTextViewBase implements IDocumentDeleteLeaseView and reports its delete lease with the outcome and the result (DocumentViewsLifecycleGuide)."
		),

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
			"scenario: WorkspaceEditApplyResult carries it to a host that reads why a language-server edit did not apply (DocumentViewsEditsGuide)."
		),

		(
			"CodeKit.Documents.Views: WorkspaceEditPlanIssueKind",
			"scenario: A host that reports why a language-server edit cannot be applied reads the type (DocumentViewsEditsGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentViewCoordinatorResult",
			"scenario: The coordinator returns it to a host that reads the common part of its operation results (DocumentViewsGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentAutosaveSkip",
			"scenario: A host that reports why an autosave left a document alone reads the entries of the autosave result (DocumentViewsHistoryGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentAutosaveSkipKind",
			"scenario: A host that tells a save the store refused from an untitled document or one a view holds switches over the kind of a skipped document (DocumentViewsHistoryGuide)."
		),

		(
			"CodeKit.Documents.Views: ChangeReviewStartOutcome",
			"scenario: A host that opens a review reads from the start result why no review started (DocumentViewsHistoryGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentViewCoordinatorExtensions",
			"extension: A host that closes tabs through the EditorTabCloser passes coordinator.IsDocumentDirty as its unsaved check (EditorGroupsGuide)."
		),

		(
			"CodeKit.Documents.Views: DocumentViewOperationFailureCodes",
			"scenario: A host matches a failure of a coordinator result against the view-layer codes (DocumentViewsGuide)."
		),

		(
			"Toolkit.EditorGroups: EditorTabRestoreDecision",
			"scenario: The restorer of a host answers with it for each saved tab (EditorGroupsGuide)."
		),

		(
			"Toolkit.EditorGroups: EditorGroupState",
			"scenario: A host reads the groups of a saved layout state, or writes a state for Arrange without a capture (EditorGroupsGuide)."
		),

		(
			"Toolkit.EditorGroups: EditorTabState",
			"scenario: The restorer of a host reads the saved tab that it answers for (EditorGroupsGuide)."
		),

		(
			"CodeKit.Documents: DocumentReplacementTargetOutcome",
			"scenario: A host that applies a computed change to several tracked documents uses the change-set applier (DocumentStoreConcurrencyGuide)."
		),

		(
			"CodeKit.Documents: DocumentReplacementTargetResult",
			"scenario: A host that applies a computed change to several tracked documents uses the change-set applier (DocumentStoreConcurrencyGuide)."
		),

		(
			"CodeKit.Documents: DocumentOperationRetry",
			"scenario: A host whose save races a watcher's reload waits a bounded time for the document instead of writing its own retry loop (DocumentStoreConcurrencyGuide)."
		),

		(
			"CodeKit.Documents: FileReadResult",
			"scenario: A host that implements IDocumentFileSystem returns it from ReadAsync (DocumentStoreFileSystemGuide)."
		),

		(
			"CodeKit.Documents: FileWriteOutcome",
			"scenario: A host that implements IDocumentFileSystem names how WriteAsync ended with it (DocumentStoreFileSystemGuide)."
		),

		(
			"CodeKit.Documents: FileWriteResult",
			"scenario: A host that implements IDocumentFileSystem returns it from WriteAsync (DocumentStoreFileSystemGuide)."
		),

		(
			"Toolkit.KeyBindings.Avalonia: KeyCodeConversion",
			"scenario: A host that converts a toolkit key itself calls it, as the extension methods of the adapter do (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings.Avalonia: KeyDownHandlingOptions",
			"scenario: A host passes it to HandleKeyDown to dispatch AltGr strokes on Windows (KeyBindingsHostingGuide)."
		),

		(
			"Toolkit.KeyBindings.Wpf: KeyCodeConversion",
			"scenario: A host that converts a toolkit key itself calls it, as the extension methods of the adapter do (KeyBindingsGuide)."
		),

		(
			"Toolkit.KeyBindings.Wpf: KeyDownHandlingOptions",
			"scenario: A host passes it to HandleKeyDown to dispatch auto-repeat or AltGr strokes (KeyBindingsHostingGuide)."
		),

		(
			"Toolkit.KeyBindings.Wpf: KeyGestureDisplayTextFormatter",
			"scenario: A WPF host whose menus show the text of WPF's own KeyGesture assigns it, so the two texts match (KeyBindingsCustomizationGuide)."
		),

		(
			"Toolkit.KeyBindings: IKeyBindingResolver",
			"scenario: A host that dispatches against its own binding source implements it alone (KeyBindingsHostingGuide)."
		),

		(
			"Toolkit.KeyBindings: IKeyBindingService",
			"scenario: A host's key binding editor, test or decorator takes the service through its contract; KeyBindingService implements it and IKeyBindingResolver is its dispatch half (KeyBindingsCustomizationGuide)."
		),

		(
			"Toolkit.KeyBindings: IKeyDisplayTextFormatter",
			"scenario: KeyBindingServiceOptions takes it, the adapters implement it, and a host with its own display format implements it too (KeyBindingsCustomizationGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingLayoutCollision",
			"scenario: A key binding editor reads each collision that GetLayoutCollisions returns and shows it as a warning (KeyBindingsHostingGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingOverrideChord",
			"scenario: A host reads or edits it in the override document that its store round-trips (KeyBindingsCustomizationGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingOverrideEntry",
			"scenario: A host reads or edits it in the override document that its store round-trips (KeyBindingsCustomizationGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingOverrideStroke",
			"scenario: A host reads or edits it in the override document that its store round-trips (KeyBindingsCustomizationGuide)."
		),

		(
			"Toolkit.KeyBindings: KeyBindingTier",
			"scenario: A host that implements IKeyBindingResolver answers about the tier that each call names (KeyBindingsHostingGuide)."
		),

		("Lsp.Client: ILanguageServerConnection", "scenario: A host with its own transport or connection uses the seam (ClientGuide)."),
		("Lsp.Client: ILanguageServerTransport", "scenario: A host with its own transport or connection uses the seam (ClientGuide)."),
		("Lsp.Client: LanguageServerConnectRequest", "scenario: A host with its own transport or connection uses the seam (ClientGuide)."),

		(
			"Lsp.Client: LanguageServerConnectionException",
			"scenario: A host catches it to cover every connection failure of the client, and a host with a client-shaped boundary of its own derives from it to report the same family (ConsumerIntegration)."
		),

		(
			"Lsp.Provider.Abstractions: LanguageServerFeatureProviderBase",
			"scenario: A host derives a fake or a decorator of the provider contract from the base and overrides the features it serves (ProviderAuthoring)."
		),

		(
			"Lsp.Provider.Abstractions: ILanguageServerCapabilitiesSource",
			"scenario: A host reads the capabilities of a provider through it after CapabilitiesChanged (ProviderAuthoring)."
		),

		(
			"CodeKit.LanguageFeatures: RenamePreview",
			"scenario: A host shows the changes of a rename to the user before it applies the edit (DocumentViewsEditsGuide)."
		),

		(
			"CodeKit.LanguageFeatures: RenamePreviewBuilder",
			"scenario: A host builds the preview of a rename edit from the texts of the documents it names (DocumentViewsEditsGuide)."
		),

		("CodeKit.LanguageFeatures: RenamePreviewEdit", "scenario: A host lists the edits of a RenamePreviewDocument (DocumentViewsEditsGuide)."),
		("CodeKit.LanguageFeatures: RenamePreviewDocument", "scenario: A host lists the documents of a RenamePreview (DocumentViewsEditsGuide)."),
		("Lsp.Protocol: FileOperationPatternPayload", "wire: A host reads the record in the filters of NegotiatedFileOperationCapabilities."),

		(
			"Lsp.Provider.Abstractions: FileOperationTargetExtensions",
			"extension: A host that creates, renames or deletes a file calls RunFileOperationAsync around its own work (ProviderAuthoringRecipeGuide)."
		),

		("Lsp.Protocol: CodeActionDisabledPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: InlineCompletionInsertTextPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Provider: ClientInfo", "scenario: A host names its application to the language server in the initialize request (ProviderGuide)."),

		(
			"Lsp.Provider: ILanguageServerLifecycleTarget",
			"scenario: A host that holds the provider interface tests for the target to offer a restart command (ConsumerIntegration)."
		),

		(
			"Lsp.Provider: ProtocolPositionConversion",
			"scenario: A host that holds a protocol position converts it to and from the text model (TextGuide)."
		),

		("Lsp.Provider: ProtocolRangeConversion", "scenario: A host that holds a protocol range converts it to and from the text model (TextGuide)."),

		(
			"Lsp.Provider: ProtocolEditConversion",
			"scenario: A host that holds a protocol text edit converts it to and from the editor edits (TextGuide)."
		),

		(
			"CodeKit.Text.Roslyn: RoslynTextConversion",
			"scenario: A host that runs Roslyn next to the text model converts its spans, changes and line positions (TextGuide)."
		),

		("Lsp.Protocol: CodeDescriptionPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: OptionalVersionedTextDocumentIdentifier", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: SymbolLocationPayload", "wire: A host reads the wire record through a Client event or a request result."),

		(
			"Toolkit.Undo: UndoCaptureRequest",
			"scenario: A host describes how to read, apply and check the state that a change replaces, instead of writing an entry class for it (UndoGuide)."
		),

		(
			"Toolkit.Undo: StepChangedEventArgs",
			"scenario: A host that keeps a journal, shows a list of activity or shares its document reads from it which step was recorded, undone, redone, joined or dropped (UndoGuide)."
		),

		(
			"Toolkit.Undo: UndoStepChangeKind",
			"scenario: A host that keeps a journal of the steps tells a record from an undo and a drop (UndoGuide)."
		),

		(
			"Toolkit.Undo: UndoDropKind",
			"scenario: A host that keeps a journal of the steps writes why a step can no longer be undone (UndoGuide)."
		),

		(
			"Toolkit.Undo: UndoEntryFactory",
			"scenario: A host records an entry that two delegates undo and redo, instead of writing an entry class for a change that memory holds (UndoGuide)."
		),

		(
			"Toolkit.Undo.Commands: UndoCommandResult",
			"scenario: An agent or a script that runs the undo command reads from the answer how the undo ended and which step blocked it (UndoGuide)."
		),

		(
			"Toolkit.Undo.Commands: UndoableAnswer",
			"scenario: A host answers a command with its result and the entry that takes the change back, and the caller of the command sees the result alone (UndoGuide)."
		),

		(
			"Toolkit.Undo.Commands: UndoableCommandFactory",
			"scenario: A host creates a command that records the entry it answers with in the group of its run (UndoGuide)."
		),

		(
			"Toolkit.Undo: UndoCaptureHandle",
			"scenario: A host commits the capture of a change when the change succeeded and disposes it when the change failed (UndoGuide)."
		),

		(
			"Toolkit.Undo: UndoCaptureOutcome",
			"scenario: A host whose flows change the same places tells the person that a change of a drag can no longer be undone (UndoGuide)."
		),

		(
			"Toolkit.Docking.AvalonDock.Wpf: DockedPanelRelationKind",
			"scenario: A host stacks one panel below another in the same column, or makes it a tab of the pane of another panel, without writing the layout text of AvalonDock (DockingGuide)."
		),

		(
			"Toolkit.Docking.AvalonDock.Wpf: DockedPanelMenuItemKind",
			"scenario: A host gives each item of the menu of a panel an icon from its own icon set, keyed by the kind of the item (DockingGuide)."
		),

		(
			"Toolkit.TreeList.Files: FileWatchFailedEventArgs",
			"scenario: A host that started the watcher of a file tree source learns from the event that the watcher failed, why, and whether a replacement runs (TreeListGuide)."
		),

		(
			"Toolkit.TreeList.Files: FileRenameRequest",
			"scenario: A host asks the user before a rename of the explorer runs, and reads the path and the typed name from the request of the question (TreeListGuide)."
		),

		(
			"Toolkit.Docking.AvalonDock.Wpf: EditorAvalonDockPresenterOptions",
			"scenario: A host that wants the bottom pane under the left and right panels, as most IDEs frame it, passes the option instead of rewriting the layout text of AvalonDock (DockingGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CompletionItemFilter",
			"scenario: A host that ranks the items of its own provider hands the completion session kernel a filter in place of the default one (EditorLanguageFeaturesCompletionPopupGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CompletionWordLocator",
			"scenario: A host whose language has another word rule hands the completion session kernel its own locator (EditorLanguageFeaturesCompletionPopupGuide)."
		),

		(
			"CodeKit.Markdown.Avalonia: CodeBlockHighlightingInstaller",
			"scenario: A host installs its own highlighting in the editor of a fenced code block through the callback it passes to the renderer (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown.Wpf: CodeBlockHighlightingInstaller",
			"scenario: A host installs its own highlighting in the editor of a fenced code block through the callback it passes to the renderer (MarkdownGuide)."
		),

		(
			"Toolkit.EditorGroups: EditorTabRestorer",
			"scenario: A host that restores a saved layout answers, for each saved tab, whether to keep it and with which object (DockingLayoutDesign)."
		),

		(
			"Toolkit.Dialogs.Avalonia: DialogWindowOwner",
			"scenario: A host whose owner is a top level with no view model behind it passes this carrier where a view model goes (DialogsGuide)."
		),

		(
			"Toolkit.Dialogs.Wpf: DialogWindowOwner",
			"scenario: A host whose owner is a WPF window with no view model behind it, such as a window that a WinForms application opens, passes this carrier where a view model goes (DialogsGuide)."
		)
	);
}
