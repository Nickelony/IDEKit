namespace Nickelony.Repository.Tests;

public sealed partial class PublicSurfaceGuardTests
{
	// A public type that no library or sample of the repository names in code, keyed "{project below Nickelony}: {type}".
	// Each reason opens with one of the keys in s_reasonKeys.
	private static readonly AllowList s_unconsumedTypes = new(
		"unconsumed public types",

		(
			"Toolkit.FileWatching: FileSnapshotDiffer",
			"scenario: A host that substitutes IFileSnapshotTracker computes the reconciliation delta of its snapshots with it (FileWatchingGuide)."
		),

		(
			"Toolkit.FileWatching: FileSnapshotEntry",
			"scenario: The value of the snapshots that IFileSnapshotTracker exchanges, which a host that substitutes the tracker reads and writes (FileWatchingGuide)."
		),

		(
			"Toolkit.FileWatching: FileWatcherStartOutcome",
			"scenario: A host that implements IFileWatcher classifies its start with it (FileWatchingGuide)."
		),

		("Toolkit.Commands: CommandAttachment", "scenario: A host that answers with a viewport capture reads it from CommandRunResult.Attachments."),
		("Toolkit.Commands: CommandCatalog", "scenario: A host registers its commands in it and gives it to a CommandRunner."),
		("Toolkit.Commands: CommandContext", "scenario: A host handler attaches a binary answer through the context it receives."),
		("Toolkit.Commands: CommandDescriptor", "scenario: A host describes each of its commands with it."),
		("Toolkit.Commands: CommandKind", "scenario: A host declares what each command does to it, and a bridge for agents hides the interactive ones."),
		("Toolkit.Commands: CommandRunner", "scenario: A host runs its commands through it from keys, menus, scripts and agents."),
		("Toolkit.Commands: CommandRunnerOptions", "scenario: A host gives its dispatcher and its undo history to the runner through it."),
		("Toolkit.Commands: CommandRunOutcome", "scenario: A host switches on how a run ended."),
		("Toolkit.Commands: CommandRunRequest", "scenario: A key handler, a script or a bridge starts a run with it."),
		("Toolkit.Commands: CommandRunResult", "scenario: A host reads the answer and the reason of a run from it."),
		("Toolkit.Commands: RanEventArgs", "scenario: A host log panel, macro recorder or audit trail reads the request and the result from it."),
		("Toolkit.Commands: CommandUnavailableException", "scenario: A host handler throws it when the state its command needs is missing."),
		("Toolkit.Commands: ICommandCatalog", "scenario: A host whose commands change while it runs implements it."),

		(
			"Lsp.Provider: LanguageServerClientCapabilitiesBuilder",
			"scenario: A host that adopts a client it built itself with LanguageServerFeatureProvider.Create builds the capability payload with it (ProviderAuthoring)."
		),

		(
			"Lsp.Provider: LanguageServerFeatureProviderOptions",
			"scenario: A host passes it to the LanguageServerFeatureProvider constructor to tune the framework (ProviderGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownDocumentModelBuilder",
			"scenario: A host that renders the content model with its own emitter parses with it (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownBlock",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownCodeSpan",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownEmphasis",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownHeading",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownImagePlaceholder",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownInline",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownLineBreak",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownLink",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownList",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownListItem",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownParagraph",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownQuote",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownSpan",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownTable",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownTableCell",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownTableRow",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownText",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
		),

		(
			"CodeKit.Markdown: MarkdownThematicBreak",
			"scenario: A node of the content model that MarkdownRenderPlanner plans from and a host with its own emitter walks (MarkdownGuide)."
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
			"CodeKit.Editor.Wpf: ILineCommentService",
			"scenario: A host that composes services per editor substitutes its own implementation (EditorUsageGuide)."
		),

		(
			"CodeKit.Editor.Avalonia: IAutoClosingService",
			"scenario: A host that composes services per editor substitutes its own implementation (EditorUsageGuide)."
		),

		(
			"CodeKit.Editor.Avalonia: ILineCommentService",
			"scenario: A host that composes services per editor substitutes its own implementation (EditorUsageGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CodeActionMargin",
			"scenario: A host that owns the left-press gesture sets OpensOnLeftClick on the margin of the presenter."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CodeActionMenuHooks",
			"scenario: A host that restyles the menu or its items passes the hooks to the presenter."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CompletionItemAdapter",
			"scenario: A host that maps its own items wraps the shared item with the adapter in CompletionItemFactory."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CompletionItemAdapterHooks",
			"scenario: A host that draws item icons, checks staleness or adjusts the insertion passes it."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: CompletionWindowPresenter",
			"adopter: tomb-gate4 TextEditorBase holds one to show the completion window."
		),

		(
			"CodeKit.LanguageFeatures.Wpf: TextEditorWorkspaceEditExtensions",
			"extension: A host that applies the document edits of a language-server workspace edit to an editor calls ApplyDocumentEdits."
		),

		("CodeKit.Editor.Wpf: LineStatusMarginBase", "scenario: A host that draws its own margin derives from it."),

		(
			"CodeKit.Editor.Wpf: TextEditorEditTarget",
			"scenario: The default edit target of the editing extensions; a host with a document store passes its own ITextEditTarget."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CodeActionMargin",
			"scenario: A host that owns the left-press gesture sets OpensOnLeftClick on the margin of the presenter."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CodeActionMenuHooks",
			"scenario: A host that restyles the menu or its items passes the hooks to the presenter."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CompletionItemAdapter",
			"scenario: A host that maps its own items wraps the shared item with the adapter in CompletionItemFactory."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CompletionItemAdapterHooks",
			"scenario: A host that draws item icons, checks staleness or adjusts the insertion passes it."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: CompletionWindowPresenter",
			"scenario: An Avalonia host shows the completion window with it as the WPF twin does for tomb-gate4, and the binding parity guard keeps the surfaces equal."
		),

		(
			"CodeKit.LanguageFeatures.Avalonia: TextEditorWorkspaceEditExtensions",
			"extension: A host that applies the document edits of a language-server workspace edit to an editor calls ApplyDocumentEdits."
		),

		("CodeKit.Editor.Avalonia: LineStatusMarginBase", "scenario: A host that draws its own margin derives from it."),

		(
			"CodeKit.Editor.Avalonia: TextEditorEditTarget",
			"scenario: The default edit target of the editing extensions; a host with a document store passes its own ITextEditTarget."
		),

		("CodeKit.Editor: AutoClosingPairKind", "adopter: tomb-gate4 TextEditorBase sets it on the quote pairs it configures."),
		("CodeKit.Editor: CommentKind", "scenario: A host that scans comments reads it from a CommentSpan."),

		(
			"CodeKit.Editor: CommentSpanEnumerator",
			"scenario: CommentOperations.EnumerateComments returns it to a host that scans comments in one forward pass."
		),

		("CodeKit.Editor: ContinuationMarkerProbe", "adopter: tomb-gate4 ErrorDetector calls EndsWithContinuationMarker."),

		(
			"CodeKit.Text: ITextEditVersionSource",
			"adopter: tomb-gate4 TextEditorWorkspaceView implements it so a prepared batch can detect a stale document."
		),

		("CodeKit.Text: LineDiffResult", "scenario: LineDiffer returns it to a host that marks the lines changed against a baseline."),
		("CodeKit.Text: TextEditPreparationIssueKind", "scenario: A host reads it from an issue that TextEditKernel reports for an invalid edit."),

		(
			"CodeKit.Text: TextEditSkipResult",
			"scenario: TextEditKernel returns it to a host that applies the valid edits of a batch and reports the rest."
		),

		(
			"CodeKit.Editor: WhitespaceOperations",
			"scenario: A host that converts the indentation of a text no editor shows, or expands every tab of it, calls it (EditorGuide)."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CodeActionExecutionOutcome",
			"scenario: A host with its own menu or key command reads the outcome of ExecuteActionAsync to tell the user why nothing changed."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CompletionFilter",
			"adopter: tomb-gate4 TRXCompletionManagerTests call CompletionFilter.FilterByWord."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CompletionPresentationState",
			"scenario: A host reads it from the controller to learn whether a list or a tooltip is showing."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: CompletionTriggerPolicy",
			"scenario: A host with its own typing rules sets one on CompletionControllerOptions.Triggers."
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
			"scenario: A host reads it from the controller to learn whether a popup is showing."
		),

		(
			"CodeKit.LanguageFeatures.Controllers: SnippetExpander",
			"scenario: A host that commits its own completion data instead of the default adapter expands a snippet with it."
		),

		("Toolkit.Subprocess: IProcessHandle", "adopter: tomb-gate4 tests return it from their fake process launcher."),

		(
			"Toolkit.Subprocess: IProcessLauncher",
			"scenario: A host that drives a started process itself takes this seam, and ProcessRunner implements it beside IProcessRunner."
		),

		(
			"CodeKit.Documents.Views: AttachedDocumentChangeKind",
			"scenario: A host that handles AttachedDocumentChanged itself, instead of through DocumentSynchronizer, switches on it."
		),

		(
			"CodeKit.Documents.Views: AttachedDocumentChangedEventArgs",
			"scenario: A host that handles AttachedDocumentChanged itself, instead of through DocumentSynchronizer, reads it."
		),

		(
			"CodeKit.Documents.Views: IDocumentDeleteLeaseView",
			"adopter: tomb-gate4 TextEditorWorkspaceView and StringEditorWorkspaceView implement it."
		),

		(
			"CodeKit.Documents.Views: IDocumentPublishingView",
			"scenario: DocumentTextViewBase implements it, and a host view of its own that holds typed text back implements it too."
		),

		("CodeKit.Documents.Views: IDocumentViewCoordinator", "adopter: tomb-gate4 composes its shell and document controllers over it."),

		(
			"CodeKit.Documents.Views: DocumentViewDeleteLeaseOutcome",
			"adopter: tomb-gate4 TextEditorWorkspaceView reports its delete lease with it."
		),

		(
			"CodeKit.Documents.Views: DocumentViewDeleteLeaseResult",
			"adopter: tomb-gate4 TextEditorWorkspaceView returns it from ApplyDeleteLease."
		),

		(
			"CodeKit.Documents.Views: DocumentViewSynchronizationIssue",
			"scenario: A host adapter for IDocumentView implements or reads the type."
		),

		(
			"CodeKit.Documents.Views: WorkspaceEditPlan",
			"scenario: WorkspaceEditApplyResult carries it to a host that reads why a language-server edit did not apply."
		),

		(
			"CodeKit.Documents.Views: WorkspaceEditPlanIssueKind",
			"scenario: A host that reports why a language-server edit cannot be applied reads the type."
		),

		(
			"CodeKit.Documents.Views: DocumentViewCoordinatorResult",
			"scenario: The coordinator returns it to a host that reads the common part of its operation results."
		),

		(
			"CodeKit.Documents.Views: DocumentViewOperationFailureCodes",
			"adopter: tomb-gate4 EditorDocumentController reports ViewRefreshFailed with it."
		),

		(
			"CodeKit.Documents: DocumentReplacementChangeSet",
			"scenario: A host that applies a computed change to several tracked documents uses the change-set applier (DocumentStoreGuide)."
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

		("CodeKit.Documents: DocumentReplacementChange", "adopter: tomb-gate4 TextWorkspaceEditApplier builds a list of them."),
		("CodeKit.Documents: FileReadResult", "adopter: tomb-gate4 RecycleBinWorkspaceFileSystem returns it from ReadAsync."),
		("CodeKit.Documents: FileReplacementOutcome", "adopter: tomb-gate4 WorkspaceDocumentManagerTests build replacement results with it."),
		("CodeKit.Documents: FileReplacementResult", "adopter: tomb-gate4 RecycleBinWorkspaceFileSystem returns it from WriteFileAsync."),

		(
			"CodeKit.Documents: DocumentOperationFailureCodes",
			"adopter: tomb-gate4 RecycleBinWorkspaceFileSystemTests compare a failure code with DeleteFailed."
		),

		("CodeKit.Documents: DocumentTextCodec", "adopter: tomb-gate4 EditorDocumentController decodes file bytes with it."),

		(
			"Toolkit.KeyBindings.Avalonia: KeyCodeConversion",
			"scenario: A host that converts a toolkit key itself calls it, as the extension methods of the adapter do."
		),

		(
			"Toolkit.KeyBindings.Wpf: KeyCodeConversion",
			"scenario: A host that converts a toolkit key itself calls it, as the extension methods of the adapter do."
		),

		("Toolkit.KeyBindings.Wpf: KeyDownHandlingOptions", "scenario: A host passes it to HandleKeyDown to dispatch auto-repeat or AltGr strokes."),

		(
			"Toolkit.KeyBindings.Wpf: KeyGestureDisplayTextFormatter",
			"scenario: A WPF host whose menus show the text of WPF's own KeyGesture assigns it, so the two texts match."
		),

		("Toolkit.KeyBindings: IKeyBindingResolver", "scenario: A host that dispatches against its own binding source implements it alone."),
		("Toolkit.KeyBindings: IKeyBindingService", "adopter: tomb-gate4 MenuService and the studio lifecycle coordinator take it."),

		(
			"Toolkit.KeyBindings: IKeyDisplayTextFormatter",
			"scenario: KeyBindingServiceOptions takes it, the adapters implement it, and a host with its own display format implements it too."
		),

		("Toolkit.KeyBindings: KeyBindingOverrideChord", "scenario: A host reads or edits it in the override document that its store round-trips."),
		("Toolkit.KeyBindings: KeyBindingOverrideEntry", "scenario: A host reads or edits it in the override document that its store round-trips."),
		("Toolkit.KeyBindings: KeyBindingOverrideStroke", "scenario: A host reads or edits it in the override document that its store round-trips."),
		(
			"Lsp.Client: IChildProcessLifetimeGuard",
			"scenario: A host replaces the platform guard through the guard factory of StdioLanguageServerTransportOptions, as ClientGuide documents."
		),

		(
			"Lsp.Client: ILanguageServerConnection",
			"scenario: A host with its own transport or connection uses the seam that ClientGuide documents."
		),

		(
			"Lsp.Client: ILanguageServerTransport",
			"scenario: A host with its own transport or connection uses the seam that ClientGuide documents."
		),

		(
			"Lsp.Client: LanguageServerConnectRequest",
			"scenario: A host with its own transport or connection uses the seam that ClientGuide documents."
		),

		(
			"Lsp.Client: LanguageServerConnectionException",
			"scenario: A host with its own transport or connection uses the seam that ClientGuide documents."
		),

		("Lsp.Lua: LuaLanguageServerOptions", "adopter: tomb-gate4 creates it to configure the Lua language server profile."),

		(
			"Lsp.Provider.Abstractions: ILanguageServerCapabilitiesSource",
			"scenario: A host reads the capabilities of a provider through it after CapabilitiesChanged."
		),

		("Lsp.Protocol: CodeActionDisabledPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: CodeActionProviderCapability", "wire: A server writes the record as part of ServerCapabilities, and a client reads it."),
		("Lsp.Protocol: CodeDescriptionPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: CommandPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: CompletionProviderCapability", "wire: A server writes the record as part of ServerCapabilities, and a client reads it."),
		("Lsp.Protocol: DiagnosticRelatedInformationPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: DiagnosticTag", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: ExecuteCommandProviderCapability", "wire: A server writes the record as part of ServerCapabilities, and a client reads it."),
		("Lsp.Protocol: OptionalVersionedTextDocumentIdentifier", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: SemanticTokensFullCapability", "wire: A server writes the record as part of ServerCapabilities, and a client reads it."),
		("Lsp.Protocol: SemanticTokensLegendCapability", "wire: A server writes the record as part of ServerCapabilities, and a client reads it."),
		("Lsp.Protocol: SemanticTokensProviderCapability", "wire: A server writes the record as part of ServerCapabilities, and a client reads it."),
		("Lsp.Protocol: SignatureHelpProviderCapability", "wire: A server writes the record as part of ServerCapabilities, and a client reads it."),
		("Lsp.Protocol: SupportedCapability", "wire: A server writes the record as part of ServerCapabilities, and a client reads it."),
		("Lsp.Protocol: SymbolLocationPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: SymbolTag", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: TextDocumentSyncCapability", "wire: A server writes the record as part of ServerCapabilities, and a client reads it."),
		("Lsp.Protocol: WorkspaceEditChangeAnnotationPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: WorkspaceResourceOperationOptionsPayload", "wire: A host reads the wire record through a Client event or a request result."),
		("Lsp.Protocol: WorkspaceSymbolProviderCapability", "wire: A server writes the record as part of ServerCapabilities, and a client reads it.")
	);
}
